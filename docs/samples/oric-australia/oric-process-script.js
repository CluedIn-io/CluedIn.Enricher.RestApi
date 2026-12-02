// REST API enricher (V2) - Aboriginal and Torres Strait Islander corporation lookup with ORIC's
// register data
//
// Looks up a golden record's Indigenous Corporation Number (ICN) in the monthly extract of the
// register of Aboriginal and Torres Strait Islander corporations that the Office of the Registrar
// of Indigenous Corporations (ORIC) publishes on data.gov.au
// (https://data.gov.au/data/dataset/aboriginal-and-torres-strait-islander-corporations-oric),
// using the portal's CKAN API, and adds the result to the golden record as oric.* properties:
//
//   oric.icn                 Indigenous Corporation Number that was looked up
//   oric.name                corporation name
//   oric.status              Registered or Deregistered
//   oric.registrationDate    date of registration (YYYY-MM-DD)
//   oric.deregistrationDate  date of deregistration (YYYY-MM-DD)
//   oric.size                corporation size: Small, Medium or Large
//   oric.abn                 Australian Business Number
//   oric.state               state or territory of the main place of business, for example NT
//   oric.postcode            postcode of the main place of business
//   oric.industrySectors     industry sectors the corporation works in
//   oric.acncRegistered      Yes when the corporation is also registered with the ACNC
//   oric.financialYear       year of the latest financial figures below, for example 2025
//   oric.totalIncome         total income band for that year, for example >=$5m
//   oric.totalAssets         total assets band for that year
//   oric.employees           number of employees band for that year, for example >24
//   oric.registerUrl         the corporation's page on ORIC's public register
//
// ORIC adds a new resource (file) to the dataset every month, so the script first asks the
// portal which resource is the newest (package_show) and remembers the answer for
// CACHE_MILLISECONDS, then searches that resource (datastore_search).
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid ICN, when the ICN isn't in
// the newest extract, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const ICN_KEY = "organization.icn";

const API_URL = "https://data.gov.au/data/api/3/action/";
// Name of ORIC's dataset on data.gov.au
const DATASET_ID = "aboriginal-and-torres-strait-islander-corporations-oric";

// How long to reuse an answer for the same ICN, and the newest resource id. 0 turns caching off.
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

// Accepts "7581", "ICN 7581" and "07581". Returns the number without leading zeros, as ORIC
// writes it, or null when the value isn't an ICN.
function parseIcn(raw) {
  const text = raw.toUpperCase().replace(/^ICN/, "").replace(/[\s.\-]/g, "");
  if (!/^\d{1,7}$/.test(text)) {
    return null;
  }
  const icn = text.replace(/^0+/, "");
  return icn === "" ? null : icn;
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

// The register writes dates as D/MM/YYYY. "1/02/1979" -> "1979-02-01"
function toDate(value) {
  const text = clean(value);
  const match = text ? /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(text) : null;
  if (!match) {
    return null;
  }
  return `${match[3]}-${match[2].length === 1 ? "0" + match[2] : match[2]}-${match[1].length === 1 ? "0" + match[1] : match[1]}`;
}

// Calls the CKAN API. Returns the parsed result, or null when there's no answer.
function callApi(action, query, what) {
  const apiResponse = http.send({
    url: `${API_URL}${action}?${query}`,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests" || status === "ServiceUnavailable") {
    throw new Error(`TooManyRequests - data.gov.au is busy (HTTP ${status}), the record will be retried`);
  }

  if (status !== "OK" || !body || body.success !== true || !body.result) {
    log(`data.gov.au could not ${what}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
    return null;
  }
  return body.result;
}

// Returns the id of the newest resource in ORIC's dataset that can be searched, or null.
function getResourceId() {
  const cacheKey = "oric:resource";
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  if (cached) {
    return String(cached);
  }

  const dataset = callApi("package_show", `id=${DATASET_ID}`, "find ORIC's newest register extract");
  const resources = dataset && Array.isArray(dataset.resources) ? dataset.resources : [];
  let newest = null;
  for (let i = 0; i < resources.length; i++) {
    const resource = resources[i];
    if (resource && resource.datastore_active === true && resource.id &&
        (!newest || String(resource.created || "") > String(newest.created || ""))) {
      newest = resource;
    }
  }

  if (!newest) {
    if (dataset) {
      log("ORIC's dataset on data.gov.au has no searchable resource.");
    }
    return null;
  }
  if (CACHE_MILLISECONDS > 0) {
    cache.set(cacheKey, String(newest.id), CACHE_MILLISECONDS);
  }
  return String(newest.id);
}

// Returns the corporation's row, or null when there's no answer to store.
function lookUp(icn) {
  const resourceId = getResourceId();
  if (!resourceId) {
    return null;
  }

  const filters = { ICN: icn };
  const result = callApi(
    "datastore_search",
    `resource_id=${encodeURIComponent(resourceId)}&limit=5&filters=${encodeURIComponent(JSON.stringify(filters))}`,
    `look up ICN ${icn}`);
  const records = result && Array.isArray(result.records) ? result.records : [];

  for (let i = 0; i < records.length; i++) {
    if (records[i] && String(records[i].ICN) === icn) {
      return records[i];
    }
  }

  if (result) {
    log(`ORIC's register has no corporation with ICN ${icn}.`);
  }
  return null;
}

function run() {
  const icn = parseIcn(getValue(ICN_KEY));
  if (!icn) {
    // No valid ICN on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `oric:${icn}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let row = cached ? parseJson(String(cached)) : null;

  if (!row) {
    row = lookUp(icn);
    if (!row) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(row), CACHE_MILLISECONDS);
    }
  }

  // The financial columns are named after the year, for example "2025 Total Income", and the
  // extract has the last three years. Use the latest year.
  let year = 0;
  const columns = Object.keys(row);
  for (let i = 0; i < columns.length; i++) {
    const match = /^(\d{4}) Total Income$/.exec(columns[i]);
    if (match && Number(match[1]) > year) {
      year = Number(match[1]);
    }
  }
  const totalIncome = year ? clean(row[`${year} Total Income`]) : null;
  const totalAssets = year ? clean(row[`${year} Total Assets`]) : null;
  const employees = year ? clean(row[`${year} Number of Employees`]) : null;

  const data = {
    "oric.icn": icn,
    "oric.name": clean(row["Corporation Name"]),
    "oric.status": clean(row["Status Reason"]),
    "oric.registrationDate": toDate(row["Registered On"]),
    "oric.deregistrationDate": toDate(row["Deregistered On"]),
    "oric.size": clean(row["Corporation Size"]),
    "oric.abn": clean(row.ABN),
    "oric.state": clean(row["State/Territory (Main place of business) (Address)"]),
    "oric.postcode": clean(row["Postcode (Main place of business) (Address)"]),
    "oric.industrySectors": clean(row["Industry Sector(s)"]),
    "oric.acncRegistered": clean(row["Corporation registered with ACNC?"]),
    "oric.financialYear": totalIncome || totalAssets || employees ? String(year) : null,
    "oric.totalIncome": totalIncome,
    "oric.totalAssets": totalAssets,
    "oric.employees": employees,
    "oric.registerUrl": clean(row.URL),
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
