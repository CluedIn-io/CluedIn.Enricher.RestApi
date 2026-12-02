// REST API enricher (V2) - Kazakh company lookup with the data.egov.kz open data API
//
// Looks up a golden record's Kazakh business identification number (BIN) in the register of
// legal entities, branches and representative offices that the Ministry of Justice publishes on
// the national open data portal (dataset gbd_ul, https://data.egov.kz/datasets/view?index=gbd_ul),
// using the portal's API version 4 (https://data.egov.kz/pages/samples), and adds the result to
// the golden record as kzegov.* properties:
//
//   kzegov.bin               12-digit BIN that was looked up
//   kzegov.name              name in Russian
//   kzegov.nameKz            name in Kazakh
//   kzegov.status            status in Russian, for example Зарегистрирован
//   kzegov.statusKz          status in Kazakh, for example Тіркелді
//   kzegov.registrationDate  date of registration (YYYY-MM-DD)
//   kzegov.address           legal address in Russian
//   kzegov.addressKz         legal address in Kazakh
//   kzegov.mainActivity      main activity (OKED) in Russian
//   kzegov.mainActivityKz    main activity (OKED) in Kazakh
//   kzegov.director          full name of the head of the entity
//
// Needs a data.egov.kz API key, entered in the enricher's API Key field. Sign in to
// data.egov.kz and get the key from For developers > Developer cabinet. See README.md next to
// this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid BIN, when the BIN isn't in
// the register, or when the API can't answer. A key that the portal rejects fails the record
// with an error, so the problem is visible on the enricher's Logs tab.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const BIN_KEY = "organization.bin";

const API_URL = "https://data.egov.kz/api/v4/gbd_ul/v1";

// The {APIKey} placeholder is replaced with the API Key field value.
const API_KEY = "{APIKey}";

// How long to reuse an answer for the same BIN. 0 turns caching off.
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

// Accepts "940140000385", "9401 4000 0385" and "BIN 940140000385" (or БИН/БСН). Returns the
// 12 digits, or null when the value isn't a valid BIN (check digit: weights 1 to 11, modulus
// 11, and weights 3 to 11, 1, 2 when the first result is 10).
function parseBin(raw) {
  const digits = raw.toUpperCase().replace(/^(BIN|БИН|БСН)/, "").replace(/[\s.\-]/g, "");
  if (!/^\d{12}$/.test(digits)) {
    return null;
  }
  let check = 0;
  for (let pass = 0; pass < 2; pass++) {
    let sum = 0;
    for (let i = 0; i < 11; i++) {
      sum += Number(digits.charAt(i)) * (((i + pass * 2) % 11) + 1);
    }
    check = sum % 11;
    if (check !== 10) {
      break;
    }
  }
  return check !== 10 && check === Number(digits.charAt(11)) ? digits : null;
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

// "1994-01-20+06:00" or "1994-01-20" -> "1994-01-20"
function dateOnly(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

// Calls the API. Returns the entity's record, or null when there's no answer to store.
function lookUp(bin) {
  const source = { size: 10, query: { bool: { must: [{ match: { bin: bin } }] } } };
  const apiResponse = http.send({
    url: `${API_URL}?apiKey=${encodeURIComponent(API_KEY)}&source=${encodeURIComponent(JSON.stringify(source))}`,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests" || status === "ServiceUnavailable") {
    throw new Error(`TooManyRequests - data.egov.kz is busy (HTTP ${status}), the record will be retried`);
  }

  if (status === "Unauthorized" || status === "Forbidden") {
    const reason = body && body.error ? ` (${body.error})` : "";
    throw new Error(`data.egov.kz rejected the API key${reason}, HTTP ${status}. Check the API Key field of the enricher.`);
  }

  // API version 4 returns an array of records; the portal's other API wraps it in { data: [...] }.
  const records = Array.isArray(body) ? body : body && Array.isArray(body.data) ? body.data : null;
  if (status !== "OK" || !records) {
    log(`data.egov.kz could not look up BIN ${bin}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
    return null;
  }

  // Many older entities are in the dataset twice: once from an older load, whose dates have no
  // time zone, and once from the load that is kept up to date, whose dates end with a UTC
  // offset (for example 1994-01-20+06:00). Prefer the up-to-date record.
  let match = null;
  for (let i = 0; i < records.length; i++) {
    const record = records[i];
    if (record && String(record.bin) === bin) {
      if (/[+-]\d{2}:\d{2}$/.test(String(record.datereg || ""))) {
        return record;
      }
      match = match || record;
    }
  }

  if (!match) {
    log(`The register of legal entities has no entity with BIN ${bin}.`);
  }
  return match;
}

function run() {
  const bin = parseBin(getValue(BIN_KEY));
  if (!bin) {
    // No valid BIN on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  if (!API_KEY) {
    log("No data.egov.kz API key. Enter it in the API Key field of the enricher.");
    return [];
  }

  const cacheKey = `kzegov:${bin}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let record = cached ? parseJson(String(cached)) : null;

  if (!record) {
    record = lookUp(bin);
    if (!record) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(record), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "kzegov.bin": bin,
    "kzegov.name": clean(record.nameru),
    "kzegov.nameKz": clean(record.namekz),
    "kzegov.status": clean(record.statusru),
    "kzegov.statusKz": clean(record.statuskz),
    "kzegov.registrationDate": dateOnly(record.datereg),
    "kzegov.address": clean(record.addressru),
    "kzegov.addressKz": clean(record.addresskz),
    "kzegov.mainActivity": clean(record.okedru),
    "kzegov.mainActivityKz": clean(record.okedkz),
    "kzegov.director": clean(record.director),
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
