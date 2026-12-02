// REST API enricher (V2) - Connecticut business lookup
//
// Looks up a golden record's Connecticut business ID (account number) in the Connecticut Business
// Registry of the Secretary of the State, using the Business Master table that is published on CT
// Open Data (https://data.ct.gov/, dataset n7gp-d28j, "Connecticut Business Registry - Business
// Master"), and adds the result to the golden record as connecticut.* properties:
//
//   connecticut.businessId                  business ID (account number) that was looked up
//   connecticut.recordId                    the registry's internal ID, which links the companion datasets (principals, agents, filings)
//   connecticut.name                        business name
//   connecticut.businessType                business type, for example LLC, Stock or Non-Stock
//   connecticut.status                      status, for example Active, Dissolved, Forfeited or Withdrawn
//   connecticut.subStatus                   sub-status, for example Annual report due
//   connecticut.citizenship                 Domestic (formed in Connecticut) or Foreign
//   connecticut.formationPlace              state or territory of formation
//   connecticut.formationCountry            country of formation
//   connecticut.nameInFormationJurisdiction name in the jurisdiction of formation (foreign businesses)
//   connecticut.registrationDate            date formed (domestic) or registered in Connecticut (foreign) (YYYY-MM-DD)
//   connecticut.beganTransactingDate        date a foreign business began transacting business in Connecticut (YYYY-MM-DD)
//   connecticut.dissolutionDate             date dissolved or withdrawn (YYYY-MM-DD)
//   connecticut.dissolutionReason           reason for an administrative dissolution or forfeiture
//   connecticut.annualReportDueDate         date the next annual report is due (YYYY-MM-DD)
//   connecticut.address                     business address, on one line
//   connecticut.city                        business address city
//   connecticut.state                       business address state
//   connecticut.postalCode                  business address ZIP code
//   connecticut.country                     business address country
//   connecticut.mailingAddress              mailing address, on one line
//   connecticut.email                       business email address
//   connecticut.naicsCode                   NAICS code, for example 551112
//   connecticut.naicsDescription            NAICS description, for example Offices of Other Holding Companies
//   connecticut.totalAuthorizedShares       total authorized shares
//   connecticut.updatedDate                 date the dataset row was last refreshed (YYYY-MM-DD)
//
// No API key is needed. An optional Socrata app token (for higher rate limits) can be entered
// in the API Key field. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid business ID, when the business
// ID isn't in the dataset, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const BUSINESS_ID_KEY = "organization.connecticutBusinessId";

// The enricher replaces {APIKey} with the API Key field value: an optional data.ct.gov
// (Socrata) app token. Leave the field empty to call the API without one.
const APP_TOKEN = "{APIKey}";

const CONNECTICUT_URL = "https://data.ct.gov/resource/n7gp-d28j.json";

// How long to reuse an answer for the same business ID. 0 turns caching off.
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

// Connecticut business IDs are 7 digits, for example 0668349. Spaces, dashes and dots are
// removed, and numbers that lost their leading zeros are padded. Returns the ID or null.
function parseBusinessId(raw) {
  const text = raw.replace(/[\s.\-]/g, "");
  if (!/^\d{1,7}$/.test(text) || /^0+$/.test(text)) {
    return null;
  }
  return ("0000000" + text).slice(-7);
}

function clean(value) {
  if (value === null || value === undefined) {
    return null;
  }
  const text = String(value).replace(/\s+/g, " ").trim();
  return text === "" ? null : text;
}

// Address parts in this dataset sometimes hold "NONE" or a stray character such as "`".
function cleanPart(value) {
  const text = clean(value);
  return text && /[A-Za-z0-9]/.test(text) && text.toUpperCase() !== "NONE" ? text : null;
}

function parseJson(text) {
  try {
    return JSON.parse(text);
  } catch (e) {
    return null;
  }
}

// Socrata dates look like "2000-12-13T00:00:00.000" (create_dt: "2026-12-01 00:15:45.2400000").
// Only the date is kept.
function formatDate(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

// Joins address parts on one line, for example "151 Farmington Avenue, Hartford, CT 06156, United States".
function formatAddress(street, unit, city, state, zip, country) {
  const stateZip = [cleanPart(state), cleanPart(zip)].filter((x) => x).join(" ");
  const parts = [cleanPart(street), cleanPart(unit), cleanPart(city), stateZip, cleanPart(country)].filter((x) => x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// mailing_address is already on one line, but with empty parts: "151 Farmington Avenue , ,Hartford ,CT ,United States ,06156".
function formatMailingAddress(value) {
  const text = clean(value);
  if (!text) {
    return null;
  }
  const parts = text.split(",").map(cleanPart).filter((x) => x);
  return parts.length > 0 ? parts.join(", ") : null;
}

// naics_code looks like "Offices of Other Holding Companies (551112)".
function naicsCode(row) {
  const match = /\((\d{2,6})\)\s*$/.exec(clean(row.naics_code) || "");
  return clean(row.naics_sub_code) || (match ? match[1] : null);
}

function naicsDescription(row) {
  const text = clean(row.naics_code);
  return text ? clean(text.replace(/\(\d{2,6}\)\s*$/, "")) : null;
}

// Calls the API. Returns the rows for the business ID (possibly none), or null when the API can't
// answer.
function lookUp(businessId) {
  const headers = [{ Key: "Accept", Value: "application/json" }];
  if (clean(APP_TOKEN)) {
    headers.push({ Key: "X-App-Token", Value: APP_TOKEN.trim() });
  }

  const apiResponse = http.send({
    url: `${CONNECTICUT_URL}?accountnumber=${businessId}`,
    method: "GET",
    headers: headers,
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - data.ct.gov is throttling requests, the record will be retried");
  }

  if ((status === "Forbidden" || status === "Unauthorized") && clean(APP_TOKEN)) {
    throw new Error(`data.ct.gov rejected the app token in the API Key field (HTTP ${status}). ${body && body.message ? body.message : ""}`);
  }

  if (status === "OK" && Array.isArray(body)) {
    return body;
  }

  log(`Connecticut Business Registry could not look up business ID ${businessId}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const businessId = parseBusinessId(getValue(BUSINESS_ID_KEY));
  if (!businessId) {
    // No valid business ID on this record (this is also what Test connection hits, because it
    // passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `connecticut:${businessId}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let row = cached ? parseJson(String(cached)) : null;

  if (!row) {
    const rows = lookUp(businessId);
    if (!rows) {
      return [];
    }
    // The business ID is unique in the dataset, so there is at most one row.
    row = rows.length > 0 && rows[0] && clean(rows[0].accountnumber) === businessId ? rows[0] : null;
    if (!row) {
      log(`Connecticut Business Registry has no business with ID ${businessId}.`);
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(row), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "connecticut.businessId": businessId,
    "connecticut.recordId": clean(row.id),
    "connecticut.name": clean(row.name),
    "connecticut.businessType": clean(row.business_type),
    "connecticut.status": clean(row.status),
    "connecticut.subStatus": clean(row.sub_status),
    "connecticut.citizenship": clean(row.citizenship),
    "connecticut.formationPlace": cleanPart(row.state_or_territory_formation) || cleanPart(row.formation_place),
    "connecticut.formationCountry": cleanPart(row.country_formation),
    "connecticut.nameInFormationJurisdiction": clean(row.business_name_in_state_country),
    "connecticut.registrationDate": formatDate(row.date_registration),
    "connecticut.beganTransactingDate": formatDate(row.began_transacting_in_ct),
    "connecticut.dissolutionDate": formatDate(row.dissolution_date),
    "connecticut.dissolutionReason": clean(row.reason_for_administrative),
    "connecticut.annualReportDueDate": formatDate(row.annual_report_due_date),
    "connecticut.address": formatAddress(row.billingstreet, row.billing_unit, row.billingcity, row.billingstate,
      row.billingpostalcode, row.billingcountry),
    "connecticut.city": cleanPart(row.billingcity),
    "connecticut.state": cleanPart(row.billingstate),
    "connecticut.postalCode": cleanPart(row.billingpostalcode),
    "connecticut.country": cleanPart(row.billingcountry),
    "connecticut.mailingAddress": formatMailingAddress(row.mailing_address),
    "connecticut.email": clean(row.business_email_address),
    "connecticut.naicsCode": naicsCode(row),
    "connecticut.naicsDescription": naicsDescription(row),
    "connecticut.totalAuthorizedShares": clean(row.total_authorized_shares),
    "connecticut.updatedDate": formatDate(row.create_dt),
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
