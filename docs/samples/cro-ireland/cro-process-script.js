// REST API enricher (V2) - Irish company lookup with the Companies Registration Office (CRO)
//
// Looks up a golden record's Irish company number in the register of the Companies Registration
// Office (CRO) by using CRO Open Services (https://services.cro.ie/), and adds the result to the
// golden record as cro.* properties:
//
//   cro.companyNumber         company number that was looked up
//   cro.name                  registered company name
//   cro.address               registered office address on one line
//   cro.eircode               Eircode of the registered office
//   cro.companyType           company type, for example LTD - Private Company Limited by Shares
//   cro.companyTypeCode       CRO company type code
//   cro.status                company status, for example Normal, Dissolved, Liquidation
//   cro.statusCode            CRO company status code
//   cro.statusDate            date of the current status (YYYY-MM-DD)
//   cro.registrationDate      date the company was registered (YYYY-MM-DD)
//   cro.lastAnnualReturnDate  date of the last annual return (YYYY-MM-DD)
//   cro.nextAnnualReturnDate  date the next annual return is due (YYYY-MM-DD)
//   cro.lastAccountsDate      date of the last accounts (YYYY-MM-DD)
//   cro.placeOfBusiness       place of business, for example Ireland
//
// Needs a CRO Open Services API key (free, after you sign CRO's terms and conditions). Enter
// "email:API key" in the enricher's API Key field, using the email address you signed up with.
// See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid company number, when no
// company is registered with it, or when the API can't answer. Missing credentials make no call;
// rejected credentials fail the record with an error that says so.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const COMPANY_NUMBER_KEY = "organization.croNumber";

const CRO_URL = "https://services.cro.ie/cws/company/";

// C looks up companies. Use B to look up registered business names instead.
const COMPANY_BUS_IND = "C";

// The {APIKey} placeholder is replaced with the API Key field value ("email:API key").
const API_KEY = "{APIKey}";

// How long to reuse an answer for the same company number. 0 turns caching off.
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

// Accepts "512080", "512 080", "CRO 512080" and "0512080". Returns the number without leading
// zeros, or null when it isn't a company number (1 to 7 digits).
function parseCompanyNumber(raw) {
  const text = raw.toUpperCase().replace(/^CRO/, "").replace(/^NO\.?/, "");
  if (/[A-Z]/.test(text)) {
    return null;
  }
  const digits = text.replace(/[^0-9]/g, "").replace(/^0+/, "");
  return /^[1-9]\d{0,6}$/.test(digits) ? digits : null;
}

// "email:API key" from the API Key field as a Basic authorization header value, or null.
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

// CRO dates are date-times such as 1981-07-08T00:00:00Z. Returns YYYY-MM-DD; .NET's default
// date (0001-01-01) means none.
function dateOnly(value) {
  const text = clean(value);
  if (!text || !/^\d{4}-\d{2}-\d{2}/.test(text) || text.indexOf("0001-01-01") === 0) {
    return null;
  }
  return text.substring(0, 10);
}

function formatAddress(company) {
  const lines = [company.company_addr_1, company.company_addr_2, company.company_addr_3, company.company_addr_4]
    .map((x) => clean(x))
    .filter((x) => !!x);
  return lines.length > 0 ? lines.join(", ") : null;
}

// Calls the API. Returns the company, or null when there's no answer to store.
function lookUp(companyNumber, authorizationHeader) {
  const apiResponse = http.send({
    // format=json: without it, CRO answers in XML.
    url: `${CRO_URL}${companyNumber}/${COMPANY_BUS_IND}?format=json&htmlEnc=0`,
    method: "GET",
    headers: [
      { Key: "Authorization", Value: authorizationHeader },
      { Key: "Accept", Value: "application/json" },
    ],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests" || status === "ServiceUnavailable") {
    throw new Error(`TooManyRequests - CRO Open Services is busy (HTTP ${status}), the record will be retried`);
  }

  if (status === "Unauthorized" || status === "Forbidden") {
    const reason = clean(String(apiResponse.Content || "").replace(/<[^>]*>/g, " ").replace(/"/g, ""));
    throw new Error(`CRO rejected the credentials in the API Key field (HTTP ${status}: ${reason}). Enter "email:API key", with the email address you signed up with.`);
  }

  // An unknown company number comes back as a company with empty values.
  if (status === "OK" && body && !Array.isArray(body) && clean(body.company_name)) {
    return body;
  }

  log(`CRO could not look up company ${companyNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const companyNumber = parseCompanyNumber(getValue(COMPANY_NUMBER_KEY));
  if (!companyNumber) {
    // No valid company number on this record (this is also what Test connection hits, because
    // it passes placeholder values instead of real ones).
    return [];
  }

  const authorizationHeader = authorization();
  if (!authorizationHeader) {
    log('No CRO credentials. Enter "email:API key" in the API Key field of the enricher.');
    return [];
  }

  const cacheKey = `cro:${COMPANY_BUS_IND}:${companyNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let company = cached ? parseJson(String(cached)) : null;

  if (!company) {
    company = lookUp(companyNumber, authorizationHeader);
    if (!company) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(company), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "cro.companyNumber": clean(company.company_num) || companyNumber,
    "cro.name": clean(company.company_name),
    "cro.address": formatAddress(company),
    "cro.eircode": clean(company.eircode),
    "cro.companyType": clean(company.comp_type_desc),
    "cro.companyTypeCode": clean(company.company_type_code),
    "cro.status": clean(company.company_status_desc),
    "cro.statusCode": clean(company.company_status_code),
    "cro.statusDate": dateOnly(company.company_status_date),
    "cro.registrationDate": dateOnly(company.company_reg_date),
    "cro.lastAnnualReturnDate": dateOnly(company.last_ar_date),
    "cro.nextAnnualReturnDate": dateOnly(company.next_ar_date),
    "cro.lastAccountsDate": dateOnly(company.last_acc_date),
    "cro.placeOfBusiness": clean(company.place_of_business),
  };

  // Leave out values CRO didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
