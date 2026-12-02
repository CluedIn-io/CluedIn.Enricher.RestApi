// REST API enricher (V2) - Texas franchise taxpayer lookup at the Texas Comptroller of Public Accounts
//
// Looks up a golden record's 11-digit Texas taxpayer number in the Comptroller of Public Accounts'
// list of active franchise taxpayers, published on the Texas Open Data Portal
// (https://data.texas.gov/, dataset 9cir-efmm, "Active Franchise Taxpayers"), and adds the result
// to the golden record as texas.* properties:
//
//   texas.taxpayerNumber          taxpayer number that was looked up
//   texas.name                    taxpayer name
//   texas.address                 taxpayer (mailing) address
//   texas.city                    city of that address
//   texas.state                   state of that address
//   texas.zipCode                 ZIP code of that address
//   texas.countyCode              Comptroller county code (0 for addresses outside Texas)
//   texas.organizationType        organization type, for example TEXAS LIMITED LIABILITY COMPANY
//   texas.organizationTypeCode    organization type code, for example CL
//   texas.sosFileNumber           Texas Secretary of State file number or certificate of authority number
//   texas.sosFileNumberType       SOS file number (Texas entity) or COA file number (foreign entity)
//   texas.sosCharterDate          date the Secretary of State chartered or registered the entity (YYYY-MM-DD)
//   texas.sosStatus               Secretary of State status, for example Active or Forfeited Franchise Tax
//   texas.sosStatusCode           Secretary of State status code, for example A
//   texas.sosStatusDate           date of that status (YYYY-MM-DD)
//   texas.rightToTransactBusiness right to transact business in Texas, for example Active or Forfeited
//   texas.responsibilityBeginDate date the taxpayer became liable for franchise tax (YYYY-MM-DD)
//   texas.exemptReasonCode        franchise tax exemption reason code, when the taxpayer is exempt
//   texas.exemptBeginDate         date the exemption began (YYYY-MM-DD)
//   texas.naicsCode               NAICS industry code
//
// This is the Comptroller's franchise tax register, not the Secretary of State's business
// register (the Secretary of State has no public API). It lists taxpayers with an active
// franchise tax account, including foreign entities registered to do business in Texas.
//
// No API key is needed. An optional Socrata app token (for higher rate limits) can be entered
// in the API Key field. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid taxpayer number, when the
// number isn't in the list, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const TAXPAYER_NUMBER_KEY = "organization.texasTaxpayerNumber";

// The enricher replaces {APIKey} with the API Key field value: an optional data.texas.gov
// (Socrata) app token. Leave the field empty to call the API without one.
const APP_TOKEN = "{APIKey}";

const TEXAS_URL = "https://data.texas.gov/resource/9cir-efmm.json";

// How long to reuse an answer for the same taxpayer number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// Code values from the Comptroller's record layout for this dataset ("Franchise Layout.docx").
const ORGANIZATION_TYPES = {
  AB: "TEXAS BUSINESS ASSOC", AC: "FRGN BUSINESS ASSOC", AF: "FOREIGN PROFESSIONAL ASSOCIATION",
  AP: "TEXAS PROFESSIONAL ASSOCIATION", AR: "OTHER ASSOCIATION", C: "CORPORATION",
  CF: "FOREIGN PROFIT CORPORATION", CI: "FOREIGN LMTD LIAB CO - OOS", CL: "TEXAS LIMITED LIABILITY COMPANY",
  CM: "FOREIGN NON-PROFIT CORP - OOS", CN: "TEXAS NON-PROFIT CORPORATION", CP: "TEXAS PROFESSIONAL CORPORATION",
  CR: "TEXAS INSURANCE CORPORATION", CS: "FOREIGN INSURANCE CORP - OOS", CT: "TEXAS PROFIT CORPORATION",
  CU: "FOREIGN PROFESSIONAL CORPORATION", CW: "TEXAS RAILROAD CORPORATION", CX: "FOREIGN RAILROAD CORPORATION",
  DC: "REGISTERED DATA CENTER", ES: "ESTATE", FP: "FINANCIAL INSTITUTION", HF: "FRGN HOLDING COMPANY",
  HS: "HISTORIC STRUCTURE", IS: "INDIVIDUAL - SOLE OWNER", J: "JOINT VENTURE", L: "LIMITED (LIABILITY) COMPANY",
  M: "LIMITED (LIABILITY) PARTNERSHIP", O: "OTHER", P: "GENERAL PARTNERSHIP", PB: "BUS GENERAL PRTNSHP",
  PF: "FRGN LIMITED PRTNSHP", PI: "IND GENERAL PRTNSHP", PL: "TX LIMITED PRTNSHP", PO: "OIL & GAS SPECIAL",
  PV: "TEXAS JOINT VENTURE", PW: "FRGN JOINT VENTURE", PX: "TX LLP REGISTRATION", PY: "FRGN LLP REGISTRATION",
  PZ: "IND SUCCESSOR PRTSHP", S: "SOLE PROPRIETORSHIP", SF: "FRGN JOINT STOCK CO", ST: "TEXAS JOINT STOCK CO",
  TF: "FOREIGN BUSINESS TRUST", TH: "TX RL EST INV TRST", TI: "FOREIGN REAL ESTATE INVESTMENT TRUST",
  TR: "TRUST", UF: "UNKNOWN - FRANCHISE", UK: "UNKNOWN",
};

const SOS_FILE_NUMBER_TYPES = {
  U: "SOS file number",
  V: "SOS certificate of authority (COA) file number",
};

const SOS_STATUSES = {
  A: "Active", B: "Consolidated", C: "Converted", D: "Dissolved", E: "Expired",
  F: "Forfeited Franchise Tax", G: "Miscellaneous", I: "Closed by FDIC", J: "State Charter Pulled",
  K: "Forfeited Registered Agent", L: "Forfeited Registered Office", M: "Merger", N: "Forfeited Hot Check",
  P: "Forfeited Court Order", R: "Reinstated", T: "Terminated", W: "Withdrawn",
  Y: "Dead at Conversion 69", Z: "Dead at Conversion 83",
};

const RIGHT_TO_TRANSACT_BUSINESS = {
  A: "Active",
  D: "Active - Eligible for Termination/Withdrawal",
  N: "Forfeited",
  I: "Franchise Tax Involuntarily Ended",
  U: "Franchise Tax Not Established",
};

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

// Accepts "17424878340", "1-74-2487834-0", "174 2487 8340", etc. Returns the 11 digits or null.
// The Comptroller doesn't publish a check digit algorithm, so only the length is checked.
function parseTaxpayerNumber(raw) {
  const text = raw.replace(/[\s.\-\/]/g, "");
  if (!/^\d{11}$/.test(text) || /^0+$/.test(text)) {
    return null;
  }
  return text;
}

// Trims the value. Some rows have values padded with spaces or line breaks.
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

// Socrata dates look like "1987-10-27T00:00:00.000". Only the date is kept.
function formatDate(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

// Ranks a row: an active right to transact business first, then an active or reinstated
// Secretary of State status. Higher is better.
function rank(row) {
  const rightToTransact = clean(row.right_to_transact_business_code);
  const sosStatus = clean(row.sos_status_code);
  return (rightToTransact === "A" || rightToTransact === "D" ? 2 : 0) +
    (sosStatus === "A" || sosStatus === "R" ? 1 : 0);
}

function statusDate(row) {
  return formatDate(row.sos_status_date) || formatDate(row.sos_charter_date) || "";
}

// Chooses one row for the taxpayer number, or null when there's none. A few taxpayers have
// more than one row (for example an old and a new Secretary of State registration).
function chooseRow(rows, taxpayerNumber) {
  const candidates = rows.filter((row) => row && clean(row.taxpayer_number) === taxpayerNumber);
  if (candidates.length === 0) {
    log(`The Texas Comptroller has no active franchise taxpayer with number ${taxpayerNumber}.`);
    return null;
  }
  candidates.sort((a, b) => rank(b) - rank(a) || (statusDate(b) > statusDate(a) ? 1 : statusDate(b) < statusDate(a) ? -1 : 0));
  return candidates[0];
}

// Calls the API. Returns the rows for the taxpayer number (possibly none), or null when the
// API can't answer.
function lookUp(taxpayerNumber) {
  const headers = [{ Key: "Accept", Value: "application/json" }];
  if (clean(APP_TOKEN)) {
    headers.push({ Key: "X-App-Token", Value: APP_TOKEN.trim() });
  }

  // starts_with rather than taxpayer_number=...: a few hundred rows have the number padded
  // with a trailing space, which an exact match misses.
  const apiResponse = http.send({
    url: `${TEXAS_URL}?$where=starts_with(taxpayer_number,'${taxpayerNumber}')`,
    method: "GET",
    headers: headers,
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - data.texas.gov is throttling requests, the record will be retried");
  }

  if ((status === "Forbidden" || status === "Unauthorized") && clean(APP_TOKEN)) {
    throw new Error(`data.texas.gov rejected the app token in the API Key field (HTTP ${status}). ${body && body.message ? body.message : ""}`);
  }

  if (status === "OK" && Array.isArray(body)) {
    return body;
  }

  log(`The Texas Comptroller could not look up taxpayer number ${taxpayerNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const taxpayerNumber = parseTaxpayerNumber(getValue(TAXPAYER_NUMBER_KEY));
  if (!taxpayerNumber) {
    // No valid taxpayer number on this record (this is also what Test connection hits, because
    // it passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `texas:${taxpayerNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let row = cached ? parseJson(String(cached)) : null;

  if (!row) {
    const rows = lookUp(taxpayerNumber);
    if (!rows) {
      return [];
    }
    row = chooseRow(rows, taxpayerNumber);
    if (!row) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(row), CACHE_MILLISECONDS);
    }
  }

  const organizationTypeCode = clean(row.taxpayer_organizational_type);
  const sosFileNumber = clean(row.secretary_of_state_sos_or_coa_file_number);
  const sosStatusCode = clean(row.sos_status_code);
  const exemptReasonCode = clean(row.current_exempt_reason_code);

  const data = {
    "texas.taxpayerNumber": taxpayerNumber,
    "texas.name": clean(row.taxpayer_name),
    "texas.address": clean(row.taxpayer_address),
    "texas.city": clean(row.taxpayer_city),
    "texas.state": clean(row.taxpayer_state),
    "texas.zipCode": clean(row.taxpayer_zip),
    "texas.countyCode": clean(row.taxpayer_county_code),
    "texas.organizationType": (organizationTypeCode && ORGANIZATION_TYPES[organizationTypeCode]) || null,
    "texas.organizationTypeCode": organizationTypeCode,
    "texas.sosFileNumber": sosFileNumber,
    "texas.sosFileNumberType": (sosFileNumber && SOS_FILE_NUMBER_TYPES[clean(row.record_type_code)]) || null,
    "texas.sosCharterDate": formatDate(row.sos_charter_date),
    "texas.sosStatus": (sosStatusCode && SOS_STATUSES[sosStatusCode]) || null,
    "texas.sosStatusCode": sosStatusCode,
    "texas.sosStatusDate": formatDate(row.sos_status_date),
    "texas.rightToTransactBusiness": RIGHT_TO_TRANSACT_BUSINESS[clean(row.right_to_transact_business_code)] || null,
    "texas.responsibilityBeginDate": formatDate(row.responsibility_beginning_date),
    "texas.exemptReasonCode": exemptReasonCode === "00" ? null : exemptReasonCode,
    "texas.exemptBeginDate": formatDate(row.exempt_begin_date),
    "texas.naicsCode": clean(row._621111),
  };

  // Leave out values the Comptroller didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null || data[key] === undefined) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
