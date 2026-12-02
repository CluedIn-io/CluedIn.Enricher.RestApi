// REST API enricher (V2) - Oregon business lookup
//
// Looks up a golden record's Oregon registry number in the business registry of the Oregon
// Secretary of State (Corporation Division), using the extract of active businesses that is
// published on Oregon's open data portal (https://data.oregon.gov/, dataset tckn-sxa6, "Active
// Businesses - ALL"), and adds the result to the golden record as oregon.* properties:
//
//   oregon.registryNumber           registry number that was looked up
//   oregon.name                     business name
//   oregon.entityType               entity type, for example DOMESTIC BUSINESS CORPORATION or ASSUMED BUSINESS NAME
//   oregon.registryDate             date the business was registered (YYYY-MM-DD)
//   oregon.jurisdiction             jurisdiction of formation, for example OR or DE
//   oregon.principalAddress         principal place of business, on one line
//   oregon.principalCity            principal place of business city
//   oregon.principalState           principal place of business state
//   oregon.principalPostalCode      principal place of business ZIP code
//   oregon.mailingAddress           mailing address, on one line
//   oregon.registeredAgent          name of the registered agent
//   oregon.registeredAgentAddress   registered agent's address, on one line
//   oregon.authorizedRepresentative name of the authorized representative (assumed business names)
//   oregon.detailsUrl               link to the business on the Secretary of State's Business Registry site
//
// The dataset has one row for each address or associated name of a business (principal place of
// business, mailing address, registered agent, authorized representative). The script uses the
// first row of each kind. The dataset lists active businesses only; an inactive business is not in
// it and gets no result.
//
// No API key is needed. An optional Socrata app token (for higher rate limits) can be entered
// in the API Key field. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid registry number, when the
// registry number isn't in the dataset, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const REGISTRY_NUMBER_KEY = "organization.oregonRegistryNumber";

// The enricher replaces {APIKey} with the API Key field value: an optional data.oregon.gov
// (Socrata) app token. Leave the field empty to call the API without one.
const APP_TOKEN = "{APIKey}";

const OREGON_URL = "https://data.oregon.gov/resource/tckn-sxa6.json";

// How long to reuse an answer for the same registry number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// A business has a handful of rows; this caps the response in case of bad data.
const MAX_ROWS = 50;

const PRINCIPAL = "PRINCIPAL PLACE OF BUSINESS";
const MAILING = "MAILING ADDRESS";
const AGENT = "REGISTERED AGENT";
const REPRESENTATIVE = "AUTHORIZED REPRESENTATIVE";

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

// Oregon registry numbers are 5 to 9 digits, for example 8739914 or 226205391. Spaces, dashes and
// dots are removed. Returns the number or null.
function parseRegistryNumber(raw) {
  const text = raw.replace(/[\s.\-]/g, "").replace(/^0+/, "");
  return /^\d{5,9}$/.test(text) ? text : null;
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

// Socrata dates look like "1969-09-08T00:00:00.000". Only the date is kept.
function formatDate(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

// Joins the address of a row on one line, for example "ONE BOWERMAN DRIVE, BEAVERTON, OR 97005".
function formatAddress(row) {
  if (!row) {
    return null;
  }
  const stateZip = [clean(row.state), clean(row.zip)].filter((x) => x).join(" ");
  const parts = [clean(row.address), clean(row.address_continued), clean(row.city), stateZip].filter((x) => x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// The associated name is an organization on record, an organization not on record, or a person.
function associatedName(row) {
  if (!row) {
    return null;
  }
  const person = [clean(row.first_name), clean(row.middle_name), clean(row.last_name), clean(row.suffix)]
    .filter((x) => x).join(" ");
  return clean(row.entity_of_record_name) || clean(row.not_of_record_entity) || clean(person);
}

// Keeps the first row of each kind of address or associated name, and only the fields the script
// uses, so that is all that is cached.
function merge(rows, registryNumber) {
  const byType = {};
  let first = null;
  for (let i = 0; i < rows.length; i++) {
    const row = rows[i];
    if (!row || clean(row.registry_number) !== registryNumber) {
      continue;
    }
    first = first || row;
    const type = clean(row.associated_name_type) || "";
    if (!byType[type]) {
      byType[type] = row;
    }
  }
  if (!first) {
    return null;
  }

  const principal = byType[PRINCIPAL] || null;
  return {
    name: clean(first.business_name),
    entityType: clean(first.entity_type),
    registryDate: formatDate(first.registry_date),
    jurisdiction: clean(first.jurisdiction),
    principalAddress: formatAddress(principal),
    principalCity: principal ? clean(principal.city) : null,
    principalState: principal ? clean(principal.state) : null,
    principalPostalCode: principal ? clean(principal.zip) : null,
    mailingAddress: formatAddress(byType[MAILING]),
    registeredAgent: associatedName(byType[AGENT]),
    registeredAgentAddress: formatAddress(byType[AGENT]),
    authorizedRepresentative: associatedName(byType[REPRESENTATIVE]),
    detailsUrl: first.business_details && clean(first.business_details.url) ? clean(first.business_details.url) : null,
  };
}

// Calls the API. Returns the rows for the registry number (possibly none), or null when the API
// can't answer.
function lookUp(registryNumber) {
  const headers = [{ Key: "Accept", Value: "application/json" }];
  if (clean(APP_TOKEN)) {
    headers.push({ Key: "X-App-Token", Value: APP_TOKEN.trim() });
  }

  const apiResponse = http.send({
    url: `${OREGON_URL}?registry_number=${registryNumber}&$order=:id&$limit=${MAX_ROWS}`,
    method: "GET",
    headers: headers,
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - data.oregon.gov is throttling requests, the record will be retried");
  }

  if ((status === "Forbidden" || status === "Unauthorized") && clean(APP_TOKEN)) {
    throw new Error(`data.oregon.gov rejected the app token in the API Key field (HTTP ${status}). ${body && body.message ? body.message : ""}`);
  }

  if (status === "OK" && Array.isArray(body)) {
    return body;
  }

  log(`Oregon active businesses could not look up registry number ${registryNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const registryNumber = parseRegistryNumber(getValue(REGISTRY_NUMBER_KEY));
  if (!registryNumber) {
    // No valid registry number on this record (this is also what Test connection hits, because
    // it passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `oregon:${registryNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let business = cached ? parseJson(String(cached)) : null;

  if (!business) {
    const rows = lookUp(registryNumber);
    if (!rows) {
      return [];
    }
    business = merge(rows, registryNumber);
    if (!business) {
      log(`Oregon active businesses has no business with registry number ${registryNumber}. It may be inactive or not exist.`);
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(business), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "oregon.registryNumber": registryNumber,
    "oregon.name": business.name,
    "oregon.entityType": business.entityType,
    "oregon.registryDate": business.registryDate,
    "oregon.jurisdiction": business.jurisdiction,
    "oregon.principalAddress": business.principalAddress,
    "oregon.principalCity": business.principalCity,
    "oregon.principalState": business.principalState,
    "oregon.principalPostalCode": business.principalPostalCode,
    "oregon.mailingAddress": business.mailingAddress,
    "oregon.registeredAgent": business.registeredAgent,
    "oregon.registeredAgentAddress": business.registeredAgentAddress,
    "oregon.authorizedRepresentative": business.authorizedRepresentative,
    "oregon.detailsUrl": business.detailsUrl,
  };

  // Leave out values the register didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null || data[key] === undefined) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
