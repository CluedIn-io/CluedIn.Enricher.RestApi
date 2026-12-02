// REST API enricher (V2) - Mauritian company lookup in CBRIS
//
// Looks up a golden record's Mauritian Business Registration Number (BRN) in the Companies and
// Businesses Registration Integrated System (CBRIS) of the Corporate and Business Registration
// Department, using the paid "CBRIS-Search-Basic-API" that Mauritius Network Services (MNS), the
// CBRIS operator, publishes on its API Mall (https://apimall.mns.mu/devportal/), and adds the
// result to the golden record as cbris.* properties:
//
//   cbris.brn                 Business Registration Number that was looked up
//   cbris.fileNumber          company file number (orgFileNo)
//   cbris.name                registered name
//   cbris.formerName          former name
//   cbris.status              status of the company, as CBRIS returns it (orgLastStaCd)
//   cbris.category            category (categoryDesc)
//   cbris.subCategory         sub-category (subCategoryDesc)
//   cbris.type                company type (orgTypeCd)
//   cbris.nature              nature of the company (orgNatureCd)
//   cbris.incorporationDate   date of incorporation (YYYY-MM-DD)
//   cbris.defunctDate         date the company became defunct (YYYY-MM-DD)
//   cbris.windingUpStatus     winding-up status
//   cbris.address             registered office address
//
// Needs an API Mall application subscribed to CBRIS-Search-Basic-API (a paid call package from
// MNS). Enter the application's consumer key and consumer secret in the enricher's API Key field
// as consumerKey:consumerSecret. The script gets an access token itself and reuses it until
// shortly before it expires. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid BRN, when the BRN isn't
// registered, or when the API can't answer. Missing credentials make no call; rejected
// credentials fail the record with an error that says so.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const BRN_KEY = "organization.brn";

const CBRIS_URL = "https://gateway-apimall.mns.mu/cbris-search-basic/basicCompanyDetails";
const TOKEN_URL = "https://apimall.mns.mu/oauth2/token";

// The {APIKey} placeholder is replaced with the API Key field value (consumerKey:consumerSecret).
const API_KEY = "{APIKey}";

// How long to reuse an answer for the same BRN. 0 turns caching off. Every call counts against
// your MNS call package, so keep the cache on.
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

// Accepts "C07000001", "c07 000 001", "C07-000001", etc. Returns the BRN in capitals, or null when
// it isn't a BRN (one letter and 8 digits; the BRN has no check digit).
function parseBrn(raw) {
  const text = raw.toUpperCase().replace(/[\s.\-\/]/g, "");
  return /^[A-Z]\d{8}$/.test(text) ? text : null;
}

function clean(value) {
  if (value === null || value === undefined) {
    return null;
  }
  const text = String(value).replace(/\s+/g, " ").trim();
  return text === "" || text.toLowerCase() === "null" ? null : text;
}

function parseJson(text) {
  try {
    return JSON.parse(text);
  } catch (e) {
    return null;
  }
}

// The API specification doesn't define a date format. Accepts YYYY-MM-DD (with or without a
// time) and DD/MM/YYYY or DD-MM-YYYY; anything else is left out.
function toDate(value) {
  const text = clean(value);
  if (!text) {
    return null;
  }
  if (/^\d{4}-\d{2}-\d{2}/.test(text)) {
    return text.substring(0, 10);
  }
  const match = /^(\d{2})[\/\-](\d{2})[\/\-](\d{4})/.exec(text);
  return match ? `${match[3]}-${match[2]}-${match[1]}` : null;
}

function credentials() {
  const value = clean(API_KEY) || "";
  const separator = value.indexOf(":");
  if (separator <= 0 || separator === value.length - 1) {
    return null;
  }
  return { clientId: value.substring(0, separator), clientSecret: value.substring(separator + 1) };
}

// WSO2 API gateway error codes: 9009xx are authentication failures (sometimes sent with HTTP 500),
// 9008xx are throttling.
function gatewayCode(body) {
  return body && body.code ? String(body.code) : "";
}

// Gets an access token with the OAuth2 client credentials grant.
function requestToken(creds) {
  const tokenResponse = http.send({
    url: TOKEN_URL,
    method: "POST",
    headers: [
      { Key: "Content-Type", Value: "application/x-www-form-urlencoded" },
      { Key: "Accept", Value: "application/json" },
    ],
    body:
      "grant_type=client_credentials" +
      `&client_id=${encodeURIComponent(creds.clientId)}` +
      `&client_secret=${encodeURIComponent(creds.clientSecret)}`,
  });

  const status = String(tokenResponse.HttpStatus || "");
  const body = parseJson(tokenResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - the MNS API Mall token endpoint is busy, the record will be retried");
  }

  if (status === "OK" && body && body.access_token) {
    return { accessToken: String(body.access_token), expiresIn: Number(body.expires_in) || 3600 };
  }

  const reason = body && (body.error || body.error_description) ? `${body.error || ""} ${body.error_description || ""}`.trim() : `HTTP ${status}`;
  if (status === "BadRequest" || status === "Unauthorized" || status === "Forbidden") {
    throw new Error(`MNS API Mall rejected the consumer key and secret in the API Key field (${reason}).`);
  }
  log(`Could not get an MNS API Mall access token. ${reason}. ${String(tokenResponse.Content || "").substring(0, 200)}`);
  return null;
}

// Returns an access token, from the cache when there's one that hasn't expired.
function getAccessToken(creds, forceNew) {
  const cacheKey = `cbris:token:${creds.clientId}`;
  if (!forceNew) {
    const cached = cache.get(cacheKey);
    if (cached) {
      return String(cached);
    }
  }

  const token = requestToken(creds);
  if (!token) {
    return null;
  }
  // Reuse the token until 5 minutes before it expires (at least 1 minute). A forced new token
  // isn't cached, because cache.set does nothing when the key already exists.
  if (!forceNew) {
    cache.set(cacheKey, token.accessToken, Math.max(60, token.expiresIn - 300) * 1000);
  }
  return token.accessToken;
}

function callApi(brn, accessToken) {
  return http.send({
    url: `${CBRIS_URL}?searchCriteria=BRN&searchParam=${encodeURIComponent(brn)}`,
    method: "GET",
    headers: [
      { Key: "Authorization", Value: `Bearer ${accessToken}` },
      { Key: "Accept", Value: "application/json" },
    ],
  });
}

function isAuthFailure(status, body) {
  return status === "Unauthorized" || status === "Forbidden" || gatewayCode(body).indexOf("9009") === 0;
}

// Calls the API. Returns the company details, or null when there's no answer to store.
function lookUp(brn, creds) {
  const accessToken = getAccessToken(creds, false);
  if (!accessToken) {
    return null;
  }

  let apiResponse = callApi(brn, accessToken);
  let status = String(apiResponse.HttpStatus || "");
  let body = parseJson(apiResponse.Content);

  // A cached token can stop working before it expires. Try once more with a new token.
  if (isAuthFailure(status, body)) {
    const newToken = getAccessToken(creds, true);
    if (!newToken) {
      return null;
    }
    apiResponse = callApi(brn, newToken);
    status = String(apiResponse.HttpStatus || "");
    body = parseJson(apiResponse.Content);
  }

  if (status === "TooManyRequests" || gatewayCode(body).indexOf("9008") === 0) {
    throw new Error("TooManyRequests - the CBRIS API is busy, the record will be retried");
  }

  if (isAuthFailure(status, body)) {
    const message = body ? body.description || body.message || "" : String(apiResponse.Content || "").substring(0, 200);
    throw new Error(`The CBRIS API rejected the credentials in the API Key field (HTTP ${status}). Check that the application is subscribed to CBRIS-Search-Basic-API. ${message}`.trim());
  }

  const info = body && body.organisationBasicInfo;
  const details = info && info.companyDetails;
  if (status === "OK" && details && clean(details.orgName)) {
    return details;
  }

  // A BRN that isn't registered, 4xx, 5xx and others
  const detail = body && body.message ? String(body.message) : String(apiResponse.Content || "").substring(0, 200);
  log(`CBRIS could not look up ${brn}. HTTP ${status}. ${detail}`);
  return null;
}

function run() {
  const brn = parseBrn(getValue(BRN_KEY));
  if (!brn) {
    // No valid BRN on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const creds = credentials();
  if (!creds) {
    log("The CBRIS API needs credentials. Enter consumerKey:consumerSecret in the enricher's API Key field.");
    return [];
  }

  const cacheKey = `cbris:${brn}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let details = cached ? parseJson(String(cached)) : null;

  if (!details) {
    details = lookUp(brn, creds);
    if (!details) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(details), CACHE_MILLISECONDS);
    }
  }

  const data = {
    "cbris.brn": brn,
    "cbris.fileNumber": clean(details.orgFileNo),
    "cbris.name": clean(details.orgName),
    "cbris.formerName": clean(details.formerOrgName),
    "cbris.status": clean(details.orgLastStaCd),
    "cbris.category": clean(details.categoryDesc),
    "cbris.subCategory": clean(details.subCategoryDesc),
    "cbris.type": clean(details.orgTypeCd),
    "cbris.nature": clean(details.orgNatureCd),
    "cbris.incorporationDate": toDate(details.orgIncorpDate),
    "cbris.defunctDate": toDate(details.defunctDate),
    "cbris.windingUpStatus": clean(details.windingUpStatus),
    "cbris.address": clean(details.companyAddress),
  };

  // Leave out values CBRIS didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
