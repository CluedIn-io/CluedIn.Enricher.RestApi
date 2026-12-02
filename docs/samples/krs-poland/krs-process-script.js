// REST API enricher (V2) - Polish company lookup in the National Court Register (KRS)
//
// Looks up a golden record's KRS number in the Polish National Court Register (Krajowy Rejestr
// Sądowy), using the Ministry of Justice's open KRS API (https://prs.ms.gov.pl/krs/openApi), and
// adds the current extract (odpis aktualny) to the golden record as krs.* properties:
//
//   krs.krsNumber              10-digit KRS number that was looked up
//   krs.register               Entrepreneurs (rejestr przedsiębiorców) or Associations (rejestr
//                              stowarzyszeń, foundations and other organizations)
//   krs.name                   registered name
//   krs.legalForm              legal form, for example SPÓŁKA AKCYJNA
//   krs.nip                    NIP (tax identification number)
//   krs.regon                  REGON (statistical number), 9 digits for a head office
//   krs.address                registered address on one line
//   krs.city                   city of the registered office (siedziba)
//   krs.voivodeship            voivodeship (province) of the registered office
//   krs.postalCode             postal code of the registered address
//   krs.country                country of the registered address
//   krs.website                website
//   krs.email                  e-mail address
//   krs.registrationDate       date the entity was entered in KRS (YYYY-MM-DD)
//   krs.lastEntryDate          date of the latest entry in the register (YYYY-MM-DD)
//   krs.mainActivityCode       PKD code of the main activity, for example 19.20.Z
//   krs.mainActivity           description of the main activity (Polish)
//   krs.shareCapital           share capital, for example 1451177561.25
//   krs.shareCapitalCurrency   currency of the share capital, for example PLN
//   krs.publicBenefitOrganization "True" / "False" - has public benefit (OPP) status
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid KRS number, when the number
// isn't registered or the entity has been deleted from the register, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const KRS_NUMBER_KEY = "organization.krsNumber";

const KRS_URL = "https://api-krs.ms.gov.pl/api/krs/OdpisAktualny/";

// How long to reuse an answer for the same KRS number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// The two registers of KRS that the open API serves. The number is looked up in the first one,
// then in the second one if it isn't found there.
const REGISTERS = [
  { code: "P", name: "Entrepreneurs" },
  { code: "S", name: "Associations" },
];

function getValue(key) {
  // A plain loop rather than vocabularies.find(...): vocabularies is a .NET list, and when
  // .find is called from inside a function, later calls return the first call's match.
  const items = vocabularies || [];
  for (let i = 0; i < items.length; i++) {
    if (items[i].Key === key) {
      const value = items[i].Value;
      return value === null || value === undefined ? "" : String(value).trim();
    }
  }
  return "";
}

// Accepts "0000028860", "28860", "KRS 0000028860", "0000 028 860", etc. Returns the number as
// 10 digits, or null when it isn't a KRS number.
function parseKrsNumber(raw) {
  const text = raw.toUpperCase().replace(/^KRS/, "");
  if (/[A-Z]/.test(text)) {
    return null;
  }
  const digits = text.replace(/[^0-9]/g, "");
  if (digits.length < 1 || digits.length > 10 || /^0+$/.test(digits)) {
    return null;
  }
  return ("0000000000" + digits).slice(-10);
}

function clean(value) {
  if (value === null || value === undefined) {
    return null;
  }
  const text = String(value).replace(/\s+/g, " ").trim();
  return text === "" ? null : text;
}

function parseJson(text) {
  try {
    return JSON.parse(text);
  } catch (e) {
    return null;
  }
}

// KRS dates are DD.MM.YYYY. Returns YYYY-MM-DD, or null.
function toDate(value) {
  const match = /^(\d{2})\.(\d{2})\.(\d{4})$/.exec(clean(value) || "");
  return match ? `${match[3]}-${match[2]}-${match[1]}` : null;
}

// KRS amounts use a decimal comma, for example "1451177561,25".
function toAmount(value) {
  const text = clean(value);
  return text ? text.replace(/\s/g, "").replace(",", ".") : null;
}

// A 14-digit REGON ending in 00000 is the head office's 9-digit REGON.
function toRegon(value) {
  const text = clean(value);
  return text && /^\d{9}00000$/.test(text) ? text.substring(0, 9) : text;
}

// Returns the address on one line, for example "CHEMIKÓW 7, 09-411 PŁOCK".
function formatAddress(address) {
  if (!address) {
    return null;
  }
  const number = [clean(address.nrDomu), clean(address.nrLokalu)].filter((x) => !!x).join("/");
  const street = clean(address.ulica)
    ? [clean(address.ulica), number].filter((x) => !!x).join(" ")
    : [clean(address.miejscowosc), number].filter((x) => !!x).join(" ");
  const town = [clean(address.kodPocztowy), clean(address.poczta) || clean(address.miejscowosc)].filter((x) => !!x).join(" ");
  const lines = [street, town].filter((x) => !!x);
  if (clean(address.kraj) && address.kraj !== "POLSKA") {
    lines.push(clean(address.kraj));
  }
  return lines.length > 0 ? lines.join(", ") : null;
}

function formatActivityCode(activity) {
  const parts = [clean(activity.kodDzial), clean(activity.kodKlasa), clean(activity.kodPodklasa)].filter((x) => !!x);
  return parts.length > 0 ? parts.join(".") : null;
}

// Calls the API for one register. Returns { status, extract }.
function lookUpInRegister(krsNumber, register) {
  const apiResponse = http.send({
    url: `${KRS_URL}${krsNumber}?rejestr=${register.code}&format=json`,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - the KRS API is busy, the record will be retried");
  }

  if (status === "OK" && body && body.odpis && body.odpis.naglowekA && body.odpis.dane) {
    return { status: status, extract: body.odpis };
  }

  // NotFound and NoContent (deleted) are reported by lookUp.
  if (status !== "NotFound" && status !== "NoContent") {
    log(`KRS could not look up ${krsNumber} in register ${register.code}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  }
  return { status: status, extract: null };
}

// Returns { register, extract }, or null when there's no answer to store.
function lookUp(krsNumber) {
  for (let i = 0; i < REGISTERS.length; i++) {
    const answer = lookUpInRegister(krsNumber, REGISTERS[i]);
    if (answer.extract) {
      return { register: REGISTERS[i].name, extract: answer.extract };
    }
    if (answer.status === "NoContent") {
      // The number is in this register, but the entity has been deleted (wykreślony), so there
      // is no current extract.
      log(`KRS ${krsNumber} has been deleted from the register, so there is no current extract.`);
      return null;
    }
    if (answer.status !== "NotFound") {
      // An error: don't try the other register.
      return null;
    }
  }
  log(`KRS ${krsNumber} isn't registered.`);
  return null;
}

// Maps the current extract to krs.* properties, leaving out values the register didn't return.
function toData(krsNumber, register, extract) {
  const header = extract.naglowekA || {};
  const section1 = extract.dane.dzial1 || {};
  const section3 = extract.dane.dzial3 || {};
  const entity = section1.danePodmiotu || {};
  const ids = entity.identyfikatory || {};
  const seatAndAddress = section1.siedzibaIAdres || {};
  const seat = seatAndAddress.siedziba || {};
  const address = seatAndAddress.adres || null;
  const capital = (section1.kapital || {}).wysokoscKapitaluZakladowego || {};
  const activities = section3.przedmiotDzialalnosci || {};
  const mainActivities = Array.isArray(activities.przedmiotPrzewazajacejDzialalnosci) ? activities.przedmiotPrzewazajacejDzialalnosci : [];
  const mainActivity = mainActivities.length > 0 ? mainActivities[0] || {} : {};

  const data = {
    "krs.krsNumber": clean(header.numerKRS) || krsNumber,
    "krs.register": register,
    "krs.name": clean(entity.nazwa),
    "krs.legalForm": clean(entity.formaPrawna),
    "krs.nip": clean(ids.nip),
    "krs.regon": toRegon(ids.regon),
    "krs.address": formatAddress(address),
    "krs.city": clean(seat.miejscowosc),
    "krs.voivodeship": clean(seat.wojewodztwo),
    "krs.postalCode": address ? clean(address.kodPocztowy) : null,
    "krs.country": address ? clean(address.kraj) : clean(seat.kraj),
    "krs.website": clean(seatAndAddress.adresStronyInternetowej),
    "krs.email": clean(seatAndAddress.adresPocztyElektronicznej),
    "krs.registrationDate": toDate(header.dataRejestracjiWKRS),
    "krs.lastEntryDate": toDate(header.dataOstatniegoWpisu),
    "krs.mainActivityCode": formatActivityCode(mainActivity),
    "krs.mainActivity": clean(mainActivity.opis),
    "krs.shareCapital": toAmount(capital.wartosc),
    "krs.shareCapitalCurrency": clean(capital.waluta),
    "krs.publicBenefitOrganization": typeof entity.czyPosiadaStatusOPP === "boolean" ? entity.czyPosiadaStatusOPP : null,
  };

  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });
  return data;
}

function run() {
  const krsNumber = parseKrsNumber(getValue(KRS_NUMBER_KEY));
  if (!krsNumber) {
    // No valid KRS number on this record (this is also what Test connection hits, because it
    // passes placeholder values instead of real ones).
    return [];
  }

  // The mapped properties are cached, not the whole extract (which can be over 60 KB).
  const cacheKey = `krs:${krsNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let data = cached ? parseJson(String(cached)) : null;

  if (!data) {
    const found = lookUp(krsNumber);
    if (!found) {
      return [];
    }
    data = toData(krsNumber, found.register, found.extract);
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(data), CACHE_MILLISECONDS);
    }
  }

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
