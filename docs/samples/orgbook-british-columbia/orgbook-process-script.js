// REST API enricher (V2) - British Columbia company lookup in OrgBook BC
//
// Looks up a golden record's BC registration number (for example BC0578072, FM0000001 or
// A0076250) in OrgBook BC (https://orgbook.gov.bc.ca/), the Province of British Columbia's public
// directory of the registrations issued by the BC Corporate Registry, and adds the result to the
// golden record as orgbook.* properties:
//
//   orgbook.registrationNumber     registration number that was looked up
//   orgbook.name                   registered name
//   orgbook.businessNumber         9-digit Canada Revenue Agency business number, when OrgBook has it
//   orgbook.entityType             registration type, for example BC Company or Sole Proprietorship
//   orgbook.entityTypeCode         registration type code, for example BC or SP
//   orgbook.status                 Active or Historical
//   orgbook.statusEffectiveDate    date of that status (YYYY-MM-DD)
//   orgbook.registrationDate       registration date (YYYY-MM-DD)
//   orgbook.nameEffectiveDate      date the current name took effect (YYYY-MM-DD)
//   orgbook.homeJurisdiction       home jurisdiction code, for example BC, or FD (federal) or OT (other) for extraprovincial companies
//   orgbook.registeredJurisdiction jurisdiction of the registration, when given
//
// OrgBook doesn't have addresses, directors or filings. BC Registries' Business API
// (https://developer.api.bcregistry.gov.bc.ca/) has them, but needs an account and charges fees.
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid registration number, when
// the number isn't in OrgBook, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const REGISTRATION_NUMBER_KEY = "organization.bcRegistrationNumber";

const ORGBOOK_URL = "https://orgbook.gov.bc.ca/api/v4/search/topic";

// How long to reuse an answer for the same registration number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// Labels that OrgBook BC itself shows (bcgov/orgbook-bc-client, src/i18n/en.json).
const ENTITY_TYPES = {
  A: "Extraprovincial Company", B: "Extraprovincial", BC: "BC Company", C: "Continuation In",
  CEM: "Cemetary", CP: "Cooperative", BEN: "Benefit Company", EPR: "Extraprovincial Registration",
  FI: "Financial Institution", FOR: "Foreign Registration", LIC: "Licensed (Extra-Pro)",
  LIB: "Public Library Association", LLC: "Limited Liability Company", PA: "Private Act", PAR: "Parish",
  PC: "Profession Company", PFS: "Pension Funded Society", QA: "CO 1860", QB: "CO 1862", QC: "CO 1878",
  QD: "CO 1890", QE: "CO 1897", REG: "Registraton (Extra-pro)", RLY: "Railways", SB: "Society Branch",
  T: "Trust", TMY: "Tramways", XCP: "Extraprovincial Cooperative", OTH: "Other", NON: "X Reference",
  ULC: "BC Unlimited Liability Company", CUL: "Continuation In as a BC ULC", UQA: "ULC CO 1860",
  UQB: "ULC CO 1862", UQC: "ULC CO 1878", UQD: "ULC CO 1890", UQE: "ULC CO 1897",
  CC: "BC Community Contribution Company", CCC: "Continuation In as a BC CC Company", S: "Society",
  XS: "Extraprovincial Society", SP: "Sole Proprietorship", GP: "General Partnership",
  LP: "Limited Partnership", XP: "Extraprovincial Limited Partnership", LL: "Limited Liability Partnership",
  XL: "Extrapro Limited Liability Partnership", MF: "Miscellaneous Firm", CS: "Continued In Society",
};

const STATUSES = { ACT: "Active", HIS: "Historical" };

// OrgBook times are UTC; the register works in Pacific time (UTC-8, or UTC-7 in summer).
const PACIFIC_OFFSET_MILLISECONDS = 7 * 60 * 60 * 1000;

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

// Accepts "BC0578072", "bc 0578072", "BC-578072", "FM0000001", "A0076250", etc.: 1 to 3 letters
// and up to 7 digits. Numbers that lost their leading zeros are padded to 7 digits.
// Returns the registration number or null.
function parseRegistrationNumber(raw) {
  const text = raw.toUpperCase().replace(/[\s.\-]/g, "");
  const match = /^([A-Z]{1,3})(\d{1,7})$/.exec(text);
  if (!match || /^0+$/.test(match[2])) {
    return null;
  }
  return match[1] + ("0000000" + match[2]).slice(-7);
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

// "1999-01-12T08:00:00+00:00" (midnight in Vancouver) becomes "1999-01-12".
function formatDate(value) {
  const text = clean(value);
  if (!text || !/^\d{4}-\d{2}-\d{2}/.test(text)) {
    return null;
  }
  const time = Date.parse(text);
  return isNaN(time) ? text.substring(0, 10) : new Date(time - PACIFIC_OFFSET_MILLISECONDS).toISOString().substring(0, 10);
}

// Reads the first value of each type from OrgBook's names or attributes (small lists).
function valuesByType(items, field) {
  const values = {};
  const list = Array.isArray(items) ? items : [];
  for (let i = 0; i < list.length; i++) {
    const type = list[i] && list[i].type;
    if (type && values[type] === undefined && clean(list[i][field])) {
      values[type] = clean(list[i][field]);
    }
  }
  return values;
}

// Calls the API. Returns the OrgBook topic for the number, an empty object when it isn't in
// OrgBook, or null when the API can't answer.
function lookUp(registrationNumber) {
  const apiResponse = http.send({
    url: `${ORGBOOK_URL}?q=${registrationNumber}&inactive=any&latest=true&revoked=false`,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - OrgBook BC is throttling requests, the record will be retried");
  }

  if (status !== "OK" || !body || !Array.isArray(body.results)) {
    log(`OrgBook BC could not look up ${registrationNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
    return null;
  }

  // The search also matches names and other text, so only the topic with this registration
  // number is used.
  const topics = body.results.filter((topic) => topic && clean(topic.source_id) &&
    clean(topic.source_id).toUpperCase() === registrationNumber);
  if (topics.length === 0) {
    log(`OrgBook BC has no registration ${registrationNumber}.`);
    return {};
  }
  // A current registration comes before a historical one.
  const current = topics.filter((topic) => topic.inactive !== true);
  return current.length > 0 ? current[0] : topics[0];
}

function run() {
  const registrationNumber = parseRegistrationNumber(getValue(REGISTRATION_NUMBER_KEY));
  if (!registrationNumber) {
    // No valid registration number on this record (this is also what Test connection hits,
    // because it passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `orgbook:${registrationNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let data = cached ? parseJson(String(cached)) : null;

  if (!data) {
    const topic = lookUp(registrationNumber);
    if (!topic || !topic.source_id) {
      return [];
    }

    const names = valuesByType(topic.names, "text");
    const attributes = valuesByType(topic.attributes, "value");
    const entityTypeCode = attributes.entity_type || null;
    const statusCode = attributes.entity_status || null;

    data = {
      "orgbook.registrationNumber": registrationNumber,
      "orgbook.name": names.entity_name || null,
      "orgbook.businessNumber": names.business_number || null,
      "orgbook.entityType": (entityTypeCode && ENTITY_TYPES[entityTypeCode]) || null,
      "orgbook.entityTypeCode": entityTypeCode,
      "orgbook.status": (statusCode && STATUSES[statusCode]) || statusCode,
      "orgbook.statusEffectiveDate": formatDate(attributes.entity_status_effective),
      "orgbook.registrationDate": formatDate(attributes.registration_date),
      "orgbook.nameEffectiveDate": formatDate(attributes.entity_name_effective),
      "orgbook.homeJurisdiction": attributes.home_jurisdiction || null,
      "orgbook.registeredJurisdiction": attributes.registered_jurisdiction || null,
    };

    // Leave out values OrgBook didn't return, so they don't overwrite existing data with blanks.
    Object.keys(data).forEach((key) => {
      if (data[key] === null || data[key] === undefined) {
        delete data[key];
      }
    });

    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(data), CACHE_MILLISECONDS);
    }
  }

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
