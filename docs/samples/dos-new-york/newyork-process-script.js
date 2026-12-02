// REST API enricher (V2) - New York corporation and business entity lookup
//
// Looks up a golden record's New York DOS ID in the Corporation and Business Entity Database of the
// New York State Department of State (Division of Corporations), using the extract of active
// entities that is published on Open NY (https://data.ny.gov/, dataset n9v6-gdp6, "Active
// Corporations: Beginning 1800"), and adds the result to the golden record as newyork.* properties:
//
//   newyork.dosId                  DOS ID that was looked up
//   newyork.name                   current entity name
//   newyork.entityType             entity type, for example DOMESTIC BUSINESS CORPORATION or FOREIGN LIMITED LIABILITY COMPANY
//   newyork.jurisdiction           state or country of jurisdiction (formation)
//   newyork.county                 county of the entity's office in New York
//   newyork.initialFilingDate      date of the initial filing with the Department of State (YYYY-MM-DD)
//   newyork.processName            name line of the address for service of process
//   newyork.processAddress         address for service of process, on one line
//   newyork.ceoName                name of the chief executive officer (business corporations)
//   newyork.registeredAgent        name of the registered agent
//   newyork.registeredAgentAddress registered agent's address, on one line
//   newyork.locationName           name line of the principal executive office (physical location)
//   newyork.locationAddress        address of the principal executive office, on one line
//
// The dataset lists active entities only; an inactive (dissolved, merged, surrendered...) entity
// is not in it and gets no result.
//
// No API key is needed. An optional Socrata app token (for higher rate limits) can be entered
// in the API Key field. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid DOS ID, when the DOS ID isn't
// in the dataset, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const DOS_ID_KEY = "organization.newYorkDosId";

// The enricher replaces {APIKey} with the API Key field value: an optional data.ny.gov
// (Socrata) app token. Leave the field empty to call the API without one.
const APP_TOKEN = "{APIKey}";

const NEW_YORK_URL = "https://data.ny.gov/resource/n9v6-gdp6.json";

// How long to reuse an answer for the same DOS ID. 0 turns caching off.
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

// DOS IDs are numbers of up to 8 digits, for example 30059 or 4154481, stored without leading
// zeros. Spaces, dashes and dots and leading zeros are removed. Returns the ID or null.
function parseDosId(raw) {
  const text = raw.replace(/[\s.\-]/g, "").replace(/^0+/, "");
  return /^\d{1,8}$/.test(text) ? text : null;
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

// Socrata dates look like "1911-06-16T00:00:00.000". Only the date is kept.
function formatDate(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

// ZIP codes are 5 or 9 digits; "122072543" becomes "12207-2543".
function formatZip(value) {
  const text = clean(value);
  return text && /^\d{9}$/.test(text) ? `${text.substring(0, 5)}-${text.substring(5)}` : text;
}

// Joins address parts on one line, for example "80 STATE STREET, ALBANY, NY 12207-2543".
function formatAddress(line1, line2, city, state, zip) {
  const stateZip = [clean(state), formatZip(zip)].filter((x) => x).join(" ");
  const parts = [clean(line1), clean(line2), clean(city), stateZip].filter((x) => x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// Calls the API. Returns the rows for the DOS ID (possibly none), or null when the API can't
// answer.
function lookUp(dosId) {
  const headers = [{ Key: "Accept", Value: "application/json" }];
  if (clean(APP_TOKEN)) {
    headers.push({ Key: "X-App-Token", Value: APP_TOKEN.trim() });
  }

  const apiResponse = http.send({
    url: `${NEW_YORK_URL}?dos_id=${dosId}`,
    method: "GET",
    headers: headers,
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - data.ny.gov is throttling requests, the record will be retried");
  }

  if ((status === "Forbidden" || status === "Unauthorized") && clean(APP_TOKEN)) {
    throw new Error(`data.ny.gov rejected the app token in the API Key field (HTTP ${status}). ${body && body.message ? body.message : ""}`);
  }

  if (status === "OK" && Array.isArray(body)) {
    return body;
  }

  log(`New York active corporations could not look up DOS ID ${dosId}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const dosId = parseDosId(getValue(DOS_ID_KEY));
  if (!dosId) {
    // No valid DOS ID on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `newyork:${dosId}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let row = cached ? parseJson(String(cached)) : null;

  if (!row) {
    const rows = lookUp(dosId);
    if (!rows) {
      return [];
    }
    // The DOS ID is unique in the dataset, so there is at most one row.
    row = rows.length > 0 && rows[0] && clean(rows[0].dos_id) === dosId ? rows[0] : null;
    if (!row) {
      log(`New York active corporations has no entity with DOS ID ${dosId}. It may be inactive or not exist.`);
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(row), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "newyork.dosId": dosId,
    "newyork.name": clean(row.current_entity_name),
    "newyork.entityType": clean(row.entity_type),
    "newyork.jurisdiction": clean(row.jurisdiction),
    "newyork.county": clean(row.county),
    "newyork.initialFilingDate": formatDate(row.initial_dos_filing_date),
    "newyork.processName": clean(row.dos_process_name),
    "newyork.processAddress": formatAddress(row.dos_process_address_1, row.dos_process_address_2, row.dos_process_city,
      row.dos_process_state, row.dos_process_zip),
    "newyork.ceoName": clean(row.chairman_name),
    "newyork.registeredAgent": clean(row.registered_agent_name),
    "newyork.registeredAgentAddress": formatAddress(row.registered_agent_address_1, row.registered_agent_address_2,
      row.registered_agent_city, row.registered_agent_state, row.registered_agent_zip),
    "newyork.locationName": clean(row.location_name),
    "newyork.locationAddress": formatAddress(row.location_address_1, row.location_address_2, row.location_city,
      row.location_state, row.location_zip),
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
