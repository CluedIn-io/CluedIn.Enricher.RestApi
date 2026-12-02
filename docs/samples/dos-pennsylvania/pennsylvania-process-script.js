// REST API enricher (V2) - Pennsylvania business lookup
//
// Looks up a golden record's Pennsylvania filing number in the business registrations of the
// Pennsylvania Department of State, using the extract of active registrations that is published
// on OpenDataPA (https://data.pa.gov/, dataset xvd7-5r2c, "Registered Businesses in PA Current by
// County Department of State"), and adds the result to the golden record as pennsylvania.*
// properties:
//
//   pennsylvania.filingNumber     filing number that was looked up (10 digits)
//   pennsylvania.name             business name, as stored in the registration system
//   pennsylvania.registrationType type of business registration, for example Domestic Limited Liability Company
//   pennsylvania.creationDate     date the business was created (YYYY-MM-DD)
//   pennsylvania.address          registered address, on one line
//   pennsylvania.city             registered address city
//   pennsylvania.state            registered address state
//   pennsylvania.postalCode       registered address ZIP code
//   pennsylvania.county           county of the registered address
//   pennsylvania.countyCode       2-digit county code (01-67, in alphabetical order)
//
// The dataset has one row for each governor or principal officer of a business, with the
// business's details repeated on each row. The script asks only for the business's details,
// grouped, so the API returns one row per business however many officers it has. The dataset
// lists active registrations only; an inactive business is not in it and gets no result.
//
// No API key is needed. An optional Socrata app token (for higher rate limits) can be entered
// in the API Key field. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid filing number, when the
// filing number isn't in the dataset, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const FILING_NUMBER_KEY = "organization.pennsylvaniaFilingNumber";

// The enricher replaces {APIKey} with the API Key field value: an optional data.pa.gov
// (Socrata) app token. Leave the field empty to call the API without one.
const APP_TOKEN = "{APIKey}";

const PENNSYLVANIA_URL = "https://data.pa.gov/resource/xvd7-5r2c.json";

// How long to reuse an answer for the same filing number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// The business's own columns. The officer columns (party_type, first_name, middle_name,
// last_name) are left out, so grouping by these returns one row per business.
const COLUMNS = "business_name_source_,filing_number,address_line1,address_line2,city,state,zip," +
  "typeofbusinessregistration,creationdate,shortcountyname,county_code";

const MAX_ROWS = 5;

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

// Filing numbers are 10 digits with leading zeros, for example 0000159516. Spaces, dashes and
// dots are removed, and numbers that lost their leading zeros are padded. Returns the number or
// null.
function parseFilingNumber(raw) {
  const text = raw.replace(/[\s.\-]/g, "");
  if (!/^\d{1,10}$/.test(text) || /^0+$/.test(text)) {
    return null;
  }
  return ("0000000000" + text).slice(-10);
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

// Socrata dates look like "1927-11-02T00:00:00.000". Only the date is kept.
function formatDate(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

// Joins address parts on one line, for example "600 North Second Street, Suite 401, Harrisburg, PA 17101".
function formatAddress(row) {
  const stateZip = [clean(row.state), clean(row.zip)].filter((x) => x).join(" ");
  const parts = [clean(row.address_line1), clean(row.address_line2), clean(row.city), stateZip].filter((x) => x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// Chooses the business's row, or null when there's none or the rows can't be told apart.
function chooseRow(rows, filingNumber) {
  const candidates = rows.filter((row) => row && clean(row.filing_number) === filingNumber);
  if (candidates.length === 0) {
    log(`Pennsylvania registered businesses has no business with filing number ${filingNumber}. It may be inactive or not exist.`);
    return null;
  }
  const best = candidates[0];
  const other = candidates.filter((row) => clean(row.business_name_source_) !== clean(best.business_name_source_));
  if (other.length > 0) {
    log(`Pennsylvania registered businesses has rows under different names for filing number ${filingNumber} (${clean(best.business_name_source_)}, ${clean(other[0].business_name_source_)}). Nothing was added.`);
    return null;
  }
  return best;
}

// Calls the API. Returns the business's rows (possibly none), or null when the API can't answer.
function lookUp(filingNumber) {
  const headers = [{ Key: "Accept", Value: "application/json" }];
  if (clean(APP_TOKEN)) {
    headers.push({ Key: "X-App-Token", Value: APP_TOKEN.trim() });
  }

  const apiResponse = http.send({
    url: `${PENNSYLVANIA_URL}?filing_number=${filingNumber}&$select=${COLUMNS}&$group=${COLUMNS}&$limit=${MAX_ROWS}`,
    method: "GET",
    headers: headers,
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - data.pa.gov is throttling requests, the record will be retried");
  }

  if ((status === "Forbidden" || status === "Unauthorized") && clean(APP_TOKEN)) {
    throw new Error(`data.pa.gov rejected the app token in the API Key field (HTTP ${status}). ${body && body.message ? body.message : ""}`);
  }

  if (status === "OK" && Array.isArray(body)) {
    return body;
  }

  log(`Pennsylvania registered businesses could not look up filing number ${filingNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const filingNumber = parseFilingNumber(getValue(FILING_NUMBER_KEY));
  if (!filingNumber) {
    // No valid filing number on this record (this is also what Test connection hits, because it
    // passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `pennsylvania:${filingNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let row = cached ? parseJson(String(cached)) : null;

  if (!row) {
    const rows = lookUp(filingNumber);
    if (!rows) {
      return [];
    }
    row = chooseRow(rows, filingNumber);
    if (!row) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(row), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "pennsylvania.filingNumber": filingNumber,
    "pennsylvania.name": clean(row.business_name_source_),
    "pennsylvania.registrationType": clean(row.typeofbusinessregistration),
    "pennsylvania.creationDate": formatDate(row.creationdate),
    "pennsylvania.address": formatAddress(row),
    "pennsylvania.city": clean(row.city),
    "pennsylvania.state": clean(row.state),
    "pennsylvania.postalCode": clean(row.zip),
    "pennsylvania.county": clean(row.shortcountyname),
    "pennsylvania.countyCode": clean(row.county_code) ? ("0" + clean(row.county_code)).slice(-2) : null,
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
