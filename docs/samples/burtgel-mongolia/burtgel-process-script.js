// REST API enricher (V2) - Mongolian legal entity lookup with the State Registration open data API
//
// Looks up a golden record's Mongolian legal entity register number (регистрийн дугаар) in the
// open data API of the General Authority for State Registration (Улсын бүртгэлийн ерөнхий газар,
// https://opendata.burtgel.gov.mn/, OpenAPI specification at /openapi/v1.json), and adds the
// result to the golden record as mnregister.* properties:
//
//   mnregister.registerNumber          7-digit register number that was looked up
//   mnregister.stateRegistrationNumber state registration number (улсын бүртгэлийн дугаар)
//   mnregister.name                    registered name
//   mnregister.legalForm               legal form, for example Төрийн өмчит хувьцаат компани
//   mnregister.legalFormCode           legal form abbreviation, for example ТӨХК
//   mnregister.status                  status, for example Хэвийн (normal)
//   mnregister.foundingDate            date of registration (YYYY-MM-DD)
//   mnregister.dissolutionDate         date the entity was dissolved or deregistered (YYYY-MM-DD)
//   mnregister.address                 registered address
//   mnregister.registryUnit            registration office, for example Улаанбаатар
//   mnregister.profitType              for-profit or non-profit
//   mnregister.ownershipType           ownership, for example Хувийн (private)
//   mnregister.founderCount            number of founders
//   mnregister.executive               name of the current executive (chief executive or director)
//   mnregister.executivePosition       that person's position, for example Гүйцэтгэх захирал
//   mnregister.activityCodes           codes of the registered activities, separated by "; "
//
// No API key is needed. An API key from the portal (for a higher quota) can be entered in the
// enricher's API Key field; it is sent in the X-Api-Key header. See README.md next to this file
// for the enricher settings.
//
// The API returns the entity's full record, including every shareholder and beneficial owner.
// The script reads only the parts it needs, and stops after the first MAX_LIST_ITEMS items of
// a list, so that large companies stay within the script engine's statement limit.
//
// A record gets no result (nothing is stored) when it has no valid register number, when the
// number isn't registered, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const REGISTER_NUMBER_KEY = "organization.mongoliaRegisterNumber";

const ENTITY_URL = "https://opendata.burtgel.gov.mn/api/v1/entity";

// The {APIKey} placeholder is replaced with the API Key field value. Optional.
const API_KEY = "{APIKey}";

// How many activities and relationships to read at most.
const MAX_LIST_ITEMS = 100;

// How long to reuse an answer for the same register number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// Status the register uses for an active activity or relationship.
const ACTIVE = "Идэвхтэй";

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

// Accepts "2613247", "261 3247" and the register's record id "mn-le-2613247". Returns the 7
// digits, or null when the value isn't a legal entity register number.
function parseRegisterNumber(raw) {
  const text = raw.toLowerCase().replace(/^mn-le-/, "").replace(/[\s.\-]/g, "");
  return /^\d{7}$/.test(text) ? text : null;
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

function dateOnly(value) {
  const text = clean(value);
  return text && /^\d{4}-\d{2}-\d{2}/.test(text) ? text.substring(0, 10) : null;
}

function list(value) {
  return Array.isArray(value) ? value : [];
}

// Picks the properties to store from the API's answer.
function toData(body, registerNumber) {
  const entity = body.entity || {};

  let executive = null;
  const relationships = list(body.relationships);
  for (let i = 0; i < relationships.length && i < MAX_LIST_ITEMS; i++) {
    const relationship = relationships[i];
    if (relationship && relationship.role === "executive" && relationship.status === ACTIVE && relationship.partyName) {
      executive = relationship;
      break;
    }
  }

  const activityCodes = [];
  const activities = list(body.activities);
  for (let i = 0; i < activities.length && i < MAX_LIST_ITEMS; i++) {
    const code = activities[i] && activities[i].status === ACTIVE ? clean(activities[i].code) : null;
    if (code && activityCodes.indexOf(code) < 0) {
      activityCodes.push(code);
    }
  }

  return {
    "mnregister.registerNumber": clean(entity.registerNumber) || registerNumber,
    "mnregister.stateRegistrationNumber": clean(entity.stateRegNumber),
    "mnregister.name": clean(entity.name),
    "mnregister.legalForm": clean(entity.companyTypeFullName),
    "mnregister.legalFormCode": clean(entity.companyTypeName),
    "mnregister.status": clean(entity.status),
    "mnregister.foundingDate": dateOnly(entity.foundingDate),
    "mnregister.dissolutionDate": dateOnly(entity.dissolutionDate),
    "mnregister.address": clean(entity.registeredAddress),
    "mnregister.registryUnit": clean(entity.registryUnit),
    "mnregister.profitType": clean(entity.profitType),
    "mnregister.ownershipType": clean(entity.ownershipType),
    "mnregister.founderCount": typeof entity.founderCount === "number" ? String(entity.founderCount) : null,
    "mnregister.executive": executive ? clean(executive.partyName) : null,
    "mnregister.executivePosition": executive ? clean(executive.positionName) : null,
    "mnregister.activityCodes": activityCodes.length > 0 ? activityCodes.join("; ") : null,
  };
}

// Calls the API. Returns the properties to store, or null when there's no answer to store.
function lookUp(registerNumber) {
  const headers = [{ Key: "Accept", Value: "application/json" }];
  if (API_KEY) {
    headers.push({ Key: "X-Api-Key", Value: API_KEY });
  }

  const apiResponse = http.send({
    url: `${ENTITY_URL}?id=${registerNumber}`,
    method: "GET",
    headers: headers,
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests" || status === "ServiceUnavailable") {
    throw new Error(`TooManyRequests - the State Registration open data API is busy or the quota is used up (HTTP ${status}), the record will be retried`);
  }

  if (status === "Unauthorized" || status === "Forbidden") {
    throw new Error(`The State Registration open data API rejected the API key (HTTP ${status}). Check the API Key field of the enricher, or leave it empty.`);
  }

  if (status === "PaymentRequired") {
    throw new Error("The State Registration open data API needs an API key with an active plan for this request (HTTP 402). Enter one in the API Key field of the enricher.");
  }

  if (status === "OK" && body && body.entity) {
    return toData(body, registerNumber);
  }

  if (status === "NotFound") {
    log(`The State Registration register has no legal entity with register number ${registerNumber}.`);
  } else {
    log(`The State Registration open data API could not look up ${registerNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  }
  return null;
}

function run() {
  const registerNumber = parseRegisterNumber(getValue(REGISTER_NUMBER_KEY));
  if (!registerNumber) {
    // No valid register number on this record (this is also what Test connection hits,
    // because it passes placeholder values instead of real ones).
    return [];
  }

  // The cache holds only the properties, not the API's full (large) answer.
  const cacheKey = `mnregister:${registerNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let data = cached ? parseJson(String(cached)) : null;

  if (!data) {
    data = lookUp(registerNumber);
    if (!data) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(data), CACHE_MILLISECONDS);
    }
  }

  // Leave out values the register didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
