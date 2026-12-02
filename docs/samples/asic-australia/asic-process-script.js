// REST API enricher (V2) - Australian company lookup with ASIC's company dataset
//
// Looks up a golden record's Australian Company Number (ACN) in the company dataset that the
// Australian Securities and Investments Commission (ASIC) publishes every week on data.gov.au
// (https://data.gov.au/data/dataset/asic-companies), using the portal's CKAN datastore search
// API, and adds the result to the golden record as asic.* properties:
//
//   asic.acn                    9-digit ACN that was looked up (the ARBN for type RACN)
//   asic.name                   current company name
//   asic.formerNames            former company names, separated by "; "
//   asic.currentNameStartDate   date the current name took effect (YYYY-MM-DD)
//   asic.abn                    Australian Business Number
//   asic.type                   company type, for example Australian public company
//   asic.typeCode               company type code, for example APUB
//   asic.class                  company class, for example Limited by shares
//   asic.classCode              company class code, for example LMSH
//   asic.subClass               company sub-class, for example Listed public company
//   asic.subClassCode           company sub-class code, for example LIST
//   asic.status                 company status, for example Registered
//   asic.statusCode             company status code, for example REGD
//   asic.registrationDate       date of registration (YYYY-MM-DD)
//   asic.deregistrationDate     date of deregistration (YYYY-MM-DD)
//   asic.previousState          state the company was first registered in, for example VIC
//   asic.stateRegistrationNumber number the company had in that state's register
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid ACN, when the ACN isn't in
// the dataset, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const ACN_KEY = "organization.acn";

const DATASTORE_URL = "https://data.gov.au/data/api/3/action/datastore_search";
// "Company Dataset - Current" resource of ASIC's company dataset on data.gov.au
const RESOURCE_ID = "5c3914e6-413e-4a2c-b890-bf8efe3eabf2";

// How long to reuse an answer for the same ACN. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// Code descriptions from the data dictionary in ASIC's Company Dataset help file.
const TYPES = {
  APTY: "Australian proprietary company",
  APUB: "Australian public company",
  FNOS: "Foreign company",
  RACN: "Registered Australian body",
};
const CLASSES = {
  LMSH: "Limited by shares",
  LMGT: "Limited by guarantee",
  LMSG: "Limited by both shares and guarantee",
  NLIA: "No liability company",
  UNLM: "Unlimited company",
  NONE: "No equivalent Australian liability",
};
const SUB_CLASSES = {
  EXPT: "Exempt proprietary company",
  HUNT: "Proprietary home unit company",
  LISN: "Company licensed to omit Limited from its name",
  LISS: "Company licensed to omit Limited from its name - superannuation trustee company",
  LIST: "Listed public company",
  NEXT: "Non-exempt proprietary company",
  NLTD: "Non-profit public company licensed to omit Limited from its name",
  PNPC: "Proprietary non-profit company",
  PROP: "Proprietary other",
  PSTC: "Proprietary superannuation trustee company",
  PUBF: "Foreign company required to lodge a balance sheet",
  RACA: "Registrable Australian corporation - association",
  RACO: "Registrable Australian corporation - non association",
  STFI: "Public company - small transferring financial institution",
  ULSN: "Unlisted public - non-profit company",
  ULSS: "Unlisted public - superannuation trustee company",
  ULST: "Unlisted public company",
};
const STATUSES = {
  REGD: "Registered",
  DRGD: "Deregistered",
  EXAD: "External administration",
  NOAC: "Not active",
  NRGD: "Not registered",
  PROV: "Provisional",
  SOFF: "Strike-off action in progress",
  DISS: "Dissolved by Special Act of Parliament",
  DIV3: "Transferred registration via Division 3",
  PEND: "Pending - schemes",
  CNCL: "Cancelled",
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

// Accepts "004 028 077", "004-028-077", "ACN 004028077", and numbers that lost their leading
// zeros (for example 4028077). Returns the 9 digits, or null when the value isn't a valid ACN
// (ASIC's check digit: weights 8 to 1, modulus 10).
function parseAcn(raw) {
  const text = raw.toUpperCase().replace(/^A\.?C\.?N\.?/, "").replace(/^ARBN/, "");
  if (/[A-Z]/.test(text)) {
    return null;
  }
  let digits = text.replace(/[\s.\-]/g, "");
  if (!/^\d{7,9}$/.test(digits)) {
    return null;
  }
  while (digits.length < 9) {
    digits = "0" + digits;
  }
  let sum = 0;
  for (let i = 0; i < 8; i++) {
    sum += Number(digits.charAt(i)) * (8 - i);
  }
  return (10 - (sum % 10)) % 10 === Number(digits.charAt(8)) ? digits : null;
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

// The dataset writes dates as DD/MM/YYYY. "13/08/1885" -> "1885-08-13"
function toDate(value) {
  const text = clean(value);
  const match = text ? /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(text) : null;
  if (!match) {
    return null;
  }
  return `${match[3]}-${match[2].length === 1 ? "0" + match[2] : match[2]}-${match[1].length === 1 ? "0" + match[1] : match[1]}`;
}

// Calls the datastore API. Returns the company's rows (one per name it has had), or null when
// there's no answer to store.
function lookUp(acn) {
  const filters = { ACN: acn };
  const apiResponse = http.send({
    url: `${DATASTORE_URL}?resource_id=${RESOURCE_ID}&limit=100&filters=${encodeURIComponent(JSON.stringify(filters))}`,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests" || status === "ServiceUnavailable") {
    throw new Error(`TooManyRequests - data.gov.au is busy (HTTP ${status}), the record will be retried`);
  }

  const records = body && body.success === true && body.result && Array.isArray(body.result.records)
    ? body.result.records
    : null;

  if (status !== "OK" || !records) {
    log(`data.gov.au could not look up ACN ${acn}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
    return null;
  }

  const rows = [];
  for (let i = 0; i < records.length; i++) {
    if (records[i] && String(records[i].ACN) === acn) {
      rows.push(records[i]);
    }
  }

  if (rows.length === 0) {
    log(`ASIC's company dataset has no company with ACN ${acn}.`);
    return null;
  }
  return rows;
}

function run() {
  const acn = parseAcn(getValue(ACN_KEY));
  if (!acn) {
    // No valid ACN on this record (this is also what Test connection hits, because it passes
    // placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `asic:${acn}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let rows = cached ? parseJson(String(cached)) : null;

  if (!rows) {
    rows = lookUp(acn);
    if (!rows) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(rows), CACHE_MILLISECONDS);
    }
  }

  // The dataset has one row for each name the company has had. The row with Current Name
  // Indicator Y has the current name; the others carry the current name and its start date in
  // Current Name and Current Name Start Date.
  let current = null;
  let history = null;
  for (let i = 0; i < rows.length; i++) {
    if (clean(rows[i]["Current Name Indicator"]) === "Y") {
      current = current || rows[i];
    } else if (!history && clean(rows[i]["Current Name"])) {
      history = rows[i];
    }
  }
  const row = current || rows[0];
  const name = current ? clean(current["Company Name"]) : clean(row["Current Name"]) || clean(row["Company Name"]);

  const formerNames = [];
  for (let i = 0; i < rows.length; i++) {
    const formerName = clean(rows[i]["Company Name"]);
    if (rows[i] !== current && formerName && formerName !== name && formerNames.indexOf(formerName) < 0) {
      formerNames.push(formerName);
    }
  }

  const typeCode = clean(row.Type);
  const classCode = clean(row.Class);
  const subClassCode = clean(row["Sub Class"]);
  const statusCode = clean(row.Status);
  const abn = clean(row.ABN);

  const data = {
    "asic.acn": acn,
    "asic.name": name,
    "asic.formerNames": formerNames.length > 0 ? formerNames.join("; ") : null,
    "asic.currentNameStartDate": history ? toDate(history["Current Name Start Date"]) : null,
    // The dataset writes 0 when a company has no ABN.
    "asic.abn": abn && abn !== "0" ? abn : null,
    "asic.type": typeCode ? TYPES[typeCode] || null : null,
    "asic.typeCode": typeCode,
    "asic.class": classCode ? CLASSES[classCode] || null : null,
    "asic.classCode": classCode,
    "asic.subClass": subClassCode ? SUB_CLASSES[subClassCode] || null : null,
    "asic.subClassCode": subClassCode,
    "asic.status": statusCode ? STATUSES[statusCode] || null : null,
    "asic.statusCode": statusCode,
    "asic.registrationDate": toDate(row["Date of Registration"]),
    "asic.deregistrationDate": toDate(row["Date of Deregistration"]),
    "asic.previousState": clean(row["Previous State of Registration"]),
    "asic.stateRegistrationNumber": clean(row["State Registration number"]),
  };

  // Leave out values the dataset didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
