// REST API enricher (V2) - Czech company lookup with ARES
//
// Looks up a golden record's Czech identification number (IČO) in ARES, the Administrative
// Register of Economic Subjects run by the Czech Ministry of Finance, using its public REST API
// (https://ares.gov.cz/swagger-ui/), and adds the result to the golden record as ares.*
// properties:
//
//   ares.ico               8-digit IČO that was looked up
//   ares.name              registered name (obchodní jméno)
//   ares.legalFormCode     legal form code, for example 121 (joint-stock company)
//   ares.vatNumber         tax identification number (DIČ), for example CZ45274649
//   ares.vatRegistered     "True" / "False" - currently registered for VAT
//   ares.address           registered office address on one line
//   ares.municipality      municipality of the registered office
//   ares.postalCode        postal code of the registered office
//   ares.region            region of the registered office
//   ares.countryCode       country code of the registered office
//   ares.establishmentDate date the entity was established (YYYY-MM-DD)
//   ares.terminationDate   date the entity ceased to exist (YYYY-MM-DD)
//   ares.dissolved         "True" when the entity has ceased to exist
//   ares.updateDate        date ARES last updated the record (YYYY-MM-DD)
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid IČO, when the IČO isn't in
// ARES, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const ICO_KEY = "organization.ico";

const ARES_URL = "https://ares.gov.cz/ekonomicke-subjekty-v-be/rest/ekonomicke-subjekty/";

// How long to reuse an answer for the same IČO. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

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

// Accepts "45274649", "452 74 649", "IČO: 45274649", a company's DIČ ("CZ45274649") and shorter
// numbers written without their leading zeros ("177041" -> "00177041"). Returns the 8 digits,
// or null when the value isn't a valid IČO (modulus 11 check digit).
function parseIco(raw) {
  const text = raw.toUpperCase().replace(/^(IČO|ICO|CZ)\s*:?\s*/, "");
  if (!/^[0-9\s]+$/.test(text)) {
    return null;
  }
  let digits = text.replace(/\s/g, "");
  if (digits.length < 6 || digits.length > 8) {
    return null;
  }
  while (digits.length < 8) {
    digits = "0" + digits;
  }
  let sum = 0;
  for (let i = 0; i < 7; i++) {
    sum += Number(digits.charAt(i)) * (8 - i);
  }
  const checkDigit = (11 - (sum % 11)) % 10;
  return checkDigit === Number(digits.charAt(7)) ? digits : null;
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

function dateOnly(value) {
  const text = clean(value);
  return text ? text.substring(0, 10) : null;
}

function formatAddress(entity) {
  const office = entity.sidlo || {};
  if (clean(office.textovaAdresa)) {
    return clean(office.textovaAdresa);
  }
  const delivery = entity.adresaDorucovaci || {};
  const lines = [delivery.radekAdresy1, delivery.radekAdresy2, delivery.radekAdresy3].map(clean).filter((x) => !!x);
  return lines.length > 0 ? lines.join(", ") : null;
}

// Calls the API. Returns the economic subject, or null when there's no answer to store.
function lookUp(ico) {
  const apiResponse = http.send({
    url: ARES_URL + ico,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - the ARES API is busy, the record will be retried");
  }

  if (status === "OK" && body && body.ico) {
    return body;
  }

  // 404 with kod NENALEZENO: the IČO isn't in ARES. 400 with kod CHYBA_VSTUPU: invalid input.
  const reason = body && body.kod ? `${body.kod}: ${body.popis}` : String(apiResponse.Content || "").substring(0, 200);
  log(`ARES could not look up ${ico}. HTTP ${status}. ${reason}`);
  return null;
}

function run() {
  const ico = parseIco(getValue(ICO_KEY));
  if (!ico) {
    // No valid IČO on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `ares:${ico}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let entity = cached ? parseJson(String(cached)) : null;

  if (!entity) {
    entity = lookUp(ico);
    if (!entity) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(entity), CACHE_MILLISECONDS);
    }
  }

  const office = entity.sidlo || {};
  const registrations = entity.seznamRegistraci || {};
  const vatState = clean(registrations.stavZdrojeDph);
  const terminationDate = dateOnly(entity.datumZaniku);

  const data = {
    "ares.ico": clean(entity.ico),
    "ares.name": clean(entity.obchodniJmeno),
    "ares.legalFormCode": clean(entity.pravniForma),
    "ares.vatNumber": clean(entity.dic),
    "ares.vatRegistered": vatState ? vatState === "AKTIVNI" : null,
    "ares.address": formatAddress(entity),
    "ares.municipality": clean(office.nazevObce),
    "ares.postalCode": clean(office.psc),
    "ares.region": clean(office.nazevKraje),
    "ares.countryCode": clean(office.kodStatu),
    "ares.establishmentDate": dateOnly(entity.datumVzniku),
    "ares.terminationDate": terminationDate,
    "ares.dissolved": terminationDate ? true : null,
    "ares.updateDate": dateOnly(entity.datumAktualizace),
  };

  // Leave out values the register didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
