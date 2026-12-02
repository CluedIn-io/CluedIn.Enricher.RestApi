// REST API enricher (V2) - Romanian taxpayer lookup with ANAF
//
// Looks up a golden record's Romanian fiscal code (CUI/CIF) in the taxpayer registers of the
// National Agency for Fiscal Administration (Agenția Națională de Administrare Fiscală, ANAF),
// using its free web service for VAT payers, PlatitorTvaRest v9
// (https://static.anaf.ro/static/10/Anaf/Informatii_R/Servicii_web/doc_WS_V9.txt), and adds
// the result to the golden record as anaf.* properties:
//
//   anaf.cui                      fiscal code (CUI/CIF) that was looked up, without RO
//   anaf.name                     registered name (denumire)
//   anaf.tradeRegisterNumber      trade register number (nrRegCom), for example J40/6743/1998
//   anaf.registrationDate         date the taxpayer was registered (YYYY-MM-DD)
//   anaf.registrationStatus       registration status, for example INREGISTRAT, RADIERE or TRANSFER(SOSIRE)
//   anaf.registrationStatusDate   date of that status (YYYY-MM-DD)
//   anaf.legalForm                legal form (forma juridică), for example SOCIETATE COMERCIALĂ PE ACȚIUNI
//   anaf.organizationForm         form of organization, for example PERSOANA JURIDICA
//   anaf.ownershipForm            form of ownership (forma de proprietate)
//   anaf.caenCode                 main activity code (CAEN), 4 digits, for example 4754
//   anaf.address                  fiscal domicile address on one line, as ANAF formats it
//   anaf.registeredOfficeAddress  registered office (sediu social) address on one line
//   anaf.city                     locality of the registered office
//   anaf.county                   county (județ) of the registered office
//   anaf.postalCode               postal code of the fiscal domicile
//   anaf.phone                    phone number of the fiscal domicile
//   anaf.taxOffice                competent tax office (organ fiscal competent)
//   anaf.vatRegistered            "True" / "False" - registered for VAT on the query date
//   anaf.vatNumber                VAT number (RO + CUI), when registered for VAT
//   anaf.vatCashAccounting        "True" / "False" - applies VAT on a cash basis (TVA la încasare)
//   anaf.splitVat                 "True" / "False" - applies split VAT payment (plata defalcată)
//   anaf.eInvoiceRegistered       "True" / "False" - in the RO e-Factura register
//   anaf.inactive                 "True" / "False" - declared an inactive taxpayer
//   anaf.inactiveDate             date it was declared inactive (YYYY-MM-DD)
//   anaf.deregistrationDate       date it was struck off (data radiere, YYYY-MM-DD)
//
// This is the tax agency's register, not the National Trade Register Office (ONRC), which has
// no free API. It includes the trade register number, legal form and registration status.
//
// No API key is needed. ANAF allows at most 1 request per second per client. See README.md next
// to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid CUI, when the CUI isn't
// registered with ANAF, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const CUI_KEY = "organization.cui";

const ANAF_URL = "https://webservicesp.anaf.ro/api/PlatitorTvaRest/v9/tva";

// How long to reuse an answer for the same CUI. 0 turns caching off.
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

// Accepts "14399840", "RO14399840", "RO 14399840", "14 399 840", etc. Returns the CUI without
// leading zeros, or null when it isn't a valid CUI (2 to 10 digits, the last one a check digit
// computed with the key 753217532).
function parseCui(raw) {
  const digits = raw.toUpperCase().replace(/^RO/, "").replace(/[\s.\-]/g, "").replace(/^0+/, "");
  if (!/^\d{2,10}$/.test(digits)) {
    return null;
  }
  const body = digits.substring(0, digits.length - 1);
  const padded = ("000000000" + body).substring(body.length);
  const weights = "753217532";
  let sum = 0;
  for (let i = 0; i < 9; i++) {
    sum += Number(padded.charAt(i)) * Number(weights.charAt(i));
  }
  const checkDigit = (sum * 10) % 11 === 10 ? 0 : (sum * 10) % 11;
  return checkDigit === Number(digits.charAt(digits.length - 1)) ? digits : null;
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
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

function bool(value) {
  return typeof value === "boolean" ? value : null;
}

// stare_inregistrare looks like "INREGISTRAT din data 29.08.2006".
function parseStatus(value) {
  const text = clean(value);
  if (!text) {
    return { status: null, date: null };
  }
  const match = /^(.*?)\s+din data\s+(\d{2})\.(\d{2})\.(\d{4})$/.exec(text);
  return match ? { status: match[1], date: `${match[4]}-${match[3]}-${match[2]}` } : { status: text, date: null };
}

// CAEN codes have 4 digits; ANAF drops a leading zero (for example 610 for 0610).
function caenCode(value) {
  const text = clean(value);
  if (!text || !/^\d{3,4}$/.test(text)) {
    return null;
  }
  return text.length === 3 ? "0" + text : text;
}

// Romanian postal codes have 6 digits; ANAF drops a leading zero (for example 60787 for 060787).
function postalCode(value) {
  const text = clean(value);
  return text && /^\d{5}$/.test(text) ? "0" + text : text;
}

function formatOffice(office) {
  if (!office) {
    return null;
  }
  const street = [clean(office.sdenumire_Strada), clean(office.snumar_Strada)].filter((x) => !!x).join(" ");
  const parts = [street, clean(office.sdetalii_Adresa), postalCode(office.scod_Postal), clean(office.sdenumire_Localitate), clean(office.sdenumire_Judet), clean(office.stara)]
    .filter((x) => !!x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// Calls the API. Returns the taxpayer (an entry of "found"), or null when there's no answer to store.
function lookUp(cui) {
  const today = new Date().toISOString().substring(0, 10);
  const apiResponse = http.send({
    url: ANAF_URL,
    method: "POST",
    headers: [
      { Key: "Content-Type", Value: "application/json" },
      { Key: "Accept", Value: "application/json" },
    ],
    body: [{ cui: Number(cui), data: today }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - the ANAF web service is busy, the record will be retried");
  }

  // A CUI that isn't registered comes back in "notFound", with HTTP 404.
  if (body && Array.isArray(body.found)) {
    for (let i = 0; i < body.found.length; i++) {
      const general = body.found[i] && body.found[i].date_generale;
      if (general && String(general.cui) === cui && clean(general.denumire)) {
        return body.found[i];
      }
    }
  }

  // Others: 400 (rejected request), 5xx, or an HTML "Request Rejected" page from ANAF's firewall.
  log(`ANAF could not look up ${cui}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const cui = parseCui(getValue(CUI_KEY));
  if (!cui) {
    // No valid CUI on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `anaf:${cui}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let taxpayer = cached ? parseJson(String(cached)) : null;

  if (!taxpayer) {
    taxpayer = lookUp(cui);
    if (!taxpayer) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(taxpayer), CACHE_MILLISECONDS);
    }
  }

  const general = taxpayer.date_generale || {};
  const vat = taxpayer.inregistrare_scop_Tva || {};
  const cashVat = taxpayer.inregistrare_RTVAI || {};
  const inactive = taxpayer.stare_inactiv || {};
  const splitVat = taxpayer.inregistrare_SplitTVA || {};
  const office = taxpayer.adresa_sediu_social || null;
  const registration = parseStatus(general.stare_inregistrare);

  const data = {
    "anaf.cui": cui,
    "anaf.name": clean(general.denumire),
    "anaf.tradeRegisterNumber": clean(general.nrRegCom),
    "anaf.registrationDate": dateOnly(general.data_inregistrare),
    "anaf.registrationStatus": registration.status,
    "anaf.registrationStatusDate": registration.date,
    "anaf.legalForm": clean(general.forma_juridica),
    "anaf.organizationForm": clean(general.forma_organizare),
    "anaf.ownershipForm": clean(general.forma_de_proprietate),
    "anaf.caenCode": caenCode(general.cod_CAEN),
    "anaf.address": clean(general.adresa),
    "anaf.registeredOfficeAddress": formatOffice(office),
    "anaf.city": office ? clean(office.sdenumire_Localitate) : null,
    "anaf.county": office ? clean(office.sdenumire_Judet) : null,
    "anaf.postalCode": postalCode(general.codPostal),
    "anaf.phone": clean(general.telefon),
    "anaf.taxOffice": clean(general.organFiscalCompetent),
    "anaf.vatRegistered": bool(vat.scpTVA),
    "anaf.vatNumber": vat.scpTVA === true ? "RO" + cui : null,
    "anaf.vatCashAccounting": bool(cashVat.statusTvaIncasare),
    "anaf.splitVat": bool(splitVat.statusSplitTVA),
    "anaf.eInvoiceRegistered": bool(general.statusRO_e_Factura),
    "anaf.inactive": bool(inactive.statusInactivi),
    "anaf.inactiveDate": dateOnly(inactive.dataInactivare),
    "anaf.deregistrationDate": dateOnly(inactive.dataRadiere),
  };

  // Leave out values ANAF didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
