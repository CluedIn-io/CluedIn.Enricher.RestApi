// REST API enricher (V2) - Swiss company lookup with Zefix
//
// Looks up a golden record's Swiss business identification number (UID, for example
// CHE-105.909.036) in Zefix, the Central Business Name Index of the Swiss commercial registers,
// by using the Zefix PublicREST API (https://www.zefix.admin.ch/ZefixPublicREST/), and adds the
// result to the golden record as zefix.* properties:
//
//   zefix.uid                 UID that was looked up, formatted as CHE-###.###.###
//   zefix.name                registered business name
//   zefix.nameTranslations    other language versions of the name, separated by "; "
//   zefix.legalForm           legal form, for example Corporation (in LANGUAGE)
//   zefix.legalFormCode       legal form code (eCH-0097), for example 0106
//   zefix.status              ACTIVE, BEING_CANCELLED (in liquidation) or CANCELLED (deleted)
//   zefix.legalSeat           legal seat (political municipality)
//   zefix.canton              canton abbreviation, for example VD
//   zefix.address             registered address on one line
//   zefix.city                town of the address
//   zefix.postalCode          Swiss postcode of the address
//   zefix.purpose             purpose, as registered (in the language of the register entry)
//   zefix.capital             nominal capital with currency, for example 100000 CHF
//   zefix.chid                CH-ID, the former 13-character commercial register number
//   zefix.ehraid              internal Zefix company ID
//   zefix.lastPublicationDate date of the last publication in the Swiss Official Gazette of Commerce (YYYY-MM-DD)
//   zefix.deletionDate        date the company was deleted from the register (YYYY-MM-DD)
//   zefix.excerptUrl          link to the cantonal commercial register excerpt
//
// Needs Zefix PublicREST credentials (free, issued on request by the Federal Registry of
// Commerce). Enter "username:password" in the enricher's API Key field. See README.md next to
// this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid UID, when no company is
// registered with it, or when the API can't answer. Missing credentials make no call; rejected
// credentials fail the record with an error that says so.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const UID_KEY = "organization.uid";

// Use https://www.zefixintg.admin.ch/ZefixPublicREST/api/v1/company/uid/ to try the setup in
// the Zefix integration (test) environment first, if you have credentials for it.
const ZEFIX_URL = "https://www.zefix.admin.ch/ZefixPublicREST/api/v1/company/uid/";

// Language of the legal form name: en, de, fr or it. Other languages are used when it's missing.
const LANGUAGE = "en";

// The {APIKey} placeholder is replaced with the API Key field value ("username:password").
const API_KEY = "{APIKey}";

// How long to reuse an answer for the same UID. 0 turns caching off.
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

// Accepts "CHE-105.909.036", "CHE105909036", "CHE-105.909.036 MWST" (the VAT number form) and
// "105909036". Returns the 9 digits, or null when it isn't a valid UID (MOD11 check digit).
function parseUid(raw) {
  const text = raw.toUpperCase().replace(/^CHE/, "").replace(/(MWST|TVA|IVA|VAT)$/, "");
  if (/[A-Z]/.test(text)) {
    return null;
  }
  const digits = text.replace(/[^0-9]/g, "");
  if (digits.length !== 9) {
    return null;
  }
  const weights = [5, 4, 3, 2, 7, 6, 5, 4];
  let sum = 0;
  for (let i = 0; i < 8; i++) {
    sum += Number(digits.charAt(i)) * weights[i];
  }
  const remainder = sum % 11;
  const checkDigit = remainder === 0 ? 0 : 11 - remainder;
  return checkDigit !== 10 && checkDigit === Number(digits.charAt(8)) ? digits : null;
}

function formatUid(digits) {
  return `CHE-${digits.substring(0, 3)}.${digits.substring(3, 6)}.${digits.substring(6, 9)}`;
}

// "username:password" from the API Key field as a Basic authorization header value, or null.
function authorization() {
  const value = String(API_KEY || "").trim();
  const separator = value.indexOf(":");
  if (separator <= 0 || separator === value.length - 1) {
    return null;
  }
  return "Basic " + stringEncoder.toBase64(value);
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

// A translated text ({ de, fr, it, en }) in LANGUAGE, or in the first other language that has it.
function translated(value) {
  if (!value) {
    return null;
  }
  if (typeof value === "string") {
    return clean(value);
  }
  const languages = [LANGUAGE, "en", "de", "fr", "it"];
  for (let i = 0; i < languages.length; i++) {
    const text = clean(value[languages[i]]);
    if (text) {
      return text;
    }
  }
  return null;
}

function formatAddress(address) {
  if (!address) {
    return null;
  }
  const street = [clean(address.street), clean(address.houseNumber)].filter((x) => !!x).join(" ");
  const town = [clean(address.swissZipCode), clean(address.city) || clean(address.town)].filter((x) => !!x).join(" ");
  const parts = [clean(address.careOf), street, clean(address.addon), clean(address.poBox), town].filter((x) => !!x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// The UID lookup returns a list (a company registered with several head offices has one entry
// for each), and sometimes a single object. Returns the active entry, or else the first one.
function pickCompany(body) {
  const list = Array.isArray(body) ? body : body && typeof body === "object" ? [body] : [];
  let first = null;
  for (let i = 0; i < list.length; i++) {
    const company = list[i];
    if (company && clean(company.name)) {
      if (company.status === "ACTIVE") {
        return company;
      }
      first = first || company;
    }
  }
  return first;
}

// Calls the API. Returns the company, or null when there's no answer to store.
function lookUp(uid, authorizationHeader) {
  const apiResponse = http.send({
    url: ZEFIX_URL + "CHE" + uid,
    method: "GET",
    headers: [
      { Key: "Authorization", Value: authorizationHeader },
      { Key: "Accept", Value: "application/json" },
    ],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests" || status === "ServiceUnavailable") {
    throw new Error(`TooManyRequests - Zefix is busy (HTTP ${status}), the record will be retried`);
  }

  if (status === "Unauthorized" || status === "Forbidden") {
    throw new Error(`Zefix rejected the credentials in the API Key field (HTTP ${status}). Enter your Zefix PublicREST "username:password".`);
  }

  const company = status === "OK" ? pickCompany(body) : null;
  if (company) {
    return company;
  }

  // 404 NOT_FOUND: no company is registered with this UID.
  const error = body && body.error ? `${body.error.type}: ${body.error.message}` : String(apiResponse.Content || "").substring(0, 200);
  log(`Zefix could not look up ${formatUid(uid)}. HTTP ${status}. ${error}`);
  return null;
}

function run() {
  const uid = parseUid(getValue(UID_KEY));
  if (!uid) {
    // No valid UID on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const authorizationHeader = authorization();
  if (!authorizationHeader) {
    log('No Zefix credentials. Enter "username:password" in the API Key field of the enricher.');
    return [];
  }

  const cacheKey = `zefix:${uid}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let company = cached ? parseJson(String(cached)) : null;

  if (!company) {
    company = lookUp(uid, authorizationHeader);
    if (!company) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(company), CACHE_MILLISECONDS);
    }
  }

  const name = clean(company.name);
  const translations = (Array.isArray(company.translation) ? company.translation : [])
    .map((x) => clean(x))
    .filter((x) => !!x && x !== name);
  const legalForm = company.legalForm || {};
  const address = company.address || null;
  const capital = clean(company.capitalNominal);

  const data = {
    "zefix.uid": formatUid(uid),
    "zefix.name": name,
    "zefix.nameTranslations": translations.length > 0 ? translations.join("; ") : null,
    "zefix.legalForm": translated(legalForm.name),
    "zefix.legalFormCode": clean(legalForm.uid),
    "zefix.status": clean(company.status),
    "zefix.legalSeat": clean(company.legalSeat),
    "zefix.canton": clean(company.canton),
    "zefix.address": formatAddress(address),
    "zefix.city": address ? clean(address.city) || clean(address.town) : null,
    "zefix.postalCode": address ? clean(address.swissZipCode) : null,
    "zefix.purpose": clean(company.purpose),
    "zefix.capital": capital ? [capital, clean(company.capitalCurrency)].filter((x) => !!x).join(" ") : null,
    "zefix.chid": clean(company.chid),
    "zefix.ehraid": clean(company.ehraid),
    "zefix.lastPublicationDate": dateOnly(company.sogcDate),
    "zefix.deletionDate": dateOnly(company.deletionDate),
    "zefix.excerptUrl": clean(company.cantonalExcerptWeb),
  };

  // Leave out values Zefix didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
