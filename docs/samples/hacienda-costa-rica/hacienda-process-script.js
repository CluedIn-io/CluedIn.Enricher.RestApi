// REST API enricher (V2) - Costa Rican taxpayer lookup with the Ministerio de Hacienda
//
// Looks up a golden record's Costa Rican cédula jurídica (legal entity identification number)
// in the taxpayer register of the Ministry of Finance's tax administration (Ministerio de
// Hacienda, Dirección General de Tributación), using its public API
// (https://api.hacienda.go.cr/docs/, endpoint /fe/ae), and adds the result to the golden record
// as hacienda.* properties:
//
//   hacienda.identification      10-digit cédula jurídica that was looked up
//   hacienda.name                name registered with the tax administration
//   hacienda.identificationType  identification type, for example Cédula jurídica
//   hacienda.taxStatus           tax registration status, for example Inscrito or Inscrito de Oficio
//   hacienda.taxRegime           tax regime, for example Régimen General
//   hacienda.taxRegimeCode       tax regime code, for example 1
//   hacienda.delinquent          "True" / "False" - has overdue tax debts (moroso)
//   hacienda.nonFiler            "True" / "False" - has missing tax returns (omiso)
//   hacienda.taxOffice           tax office that manages the taxpayer (administración tributaria)
//   hacienda.mainActivityCode    code of the main economic activity, for example 4520.0
//   hacienda.mainActivity        description of the main economic activity (Spanish)
//   hacienda.activityCodes       codes of all active economic activities, separated by "; "
//
// This is the tax administration's taxpayer record, not the National Registry (Registro
// Nacional) company record: it has no incorporation date, address, directors or capital. The
// Registro Nacional has no public API.
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid cédula jurídica, when the
// number isn't in the taxpayer register, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const CEDULA_JURIDICA_KEY = "organization.cedulaJuridica";

const HACIENDA_URL = "https://api.hacienda.go.cr/fe/ae?identificacion=";

// How long to reuse an answer for the same number. 0 turns caching off. The Ministerio de
// Hacienda asks API users to cache answers, and blocks IP addresses that send too many requests.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

const IDENTIFICATION_TYPES = {
  "01": "Cédula física",
  "02": "Cédula jurídica",
  "03": "DIMEX",
  "04": "NITE",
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

// Accepts "3101005744", "3-101-005744", "3 101 005744", etc. Returns the 10 digits, or null when
// it isn't a cédula jurídica (10 digits, not starting with 0). The cédula jurídica has no check
// digit. Personal identification numbers (cédula física, DIMEX) are not looked up.
function parseCedulaJuridica(raw) {
  const text = raw.replace(/[\s.\-]/g, "");
  return /^[1-9]\d{9}$/.test(text) ? text : null;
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

function yesNo(value) {
  const text = clean(value);
  return text === "SI" ? true : text === "NO" ? false : null;
}

// Calls the API. Returns the taxpayer, or null when there's no answer to store.
function lookUp(cedula) {
  const apiResponse = http.send({
    url: HACIENDA_URL + cedula,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - the Ministerio de Hacienda API is busy, the record will be retried");
  }

  if (status === "OK" && body && clean(body.nombre)) {
    return body;
  }

  // 404: the number isn't in the taxpayer register. 400 and 403 (an HTML page): the API didn't
  // accept the number, or has blocked this IP address for sending too many requests.
  const detail = body && body.status ? String(body.status) : String(apiResponse.Content || "").substring(0, 200);
  log(`Ministerio de Hacienda could not look up ${cedula}. HTTP ${status}. ${detail}`);
  return null;
}

function run() {
  const cedula = parseCedulaJuridica(getValue(CEDULA_JURIDICA_KEY));
  if (!cedula) {
    // No valid cédula jurídica on this record (this is also what Test connection hits, because
    // it passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `hacienda:${cedula}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let taxpayer = cached ? parseJson(String(cached)) : null;

  if (!taxpayer) {
    taxpayer = lookUp(cedula);
    if (!taxpayer) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(taxpayer), CACHE_MILLISECONDS);
    }
  }

  const regime = taxpayer.regimen || {};
  const situation = taxpayer.situacion || {};
  const activities = (Array.isArray(taxpayer.actividades) ? taxpayer.actividades : [])
    .filter((x) => x && clean(x.codigo) && clean(x.estado) === "A");
  let mainActivity = null;
  for (let i = 0; i < activities.length; i++) {
    if (clean(activities[i].tipo) === "P") {
      mainActivity = activities[i];
      break;
    }
  }
  mainActivity = mainActivity || {};
  const typeCode = clean(taxpayer.tipoIdentificacion);

  const data = {
    "hacienda.identification": cedula,
    "hacienda.name": clean(taxpayer.nombre),
    "hacienda.identificationType": typeCode ? IDENTIFICATION_TYPES[typeCode] || typeCode : null,
    "hacienda.taxStatus": clean(situation.estado),
    "hacienda.taxRegime": clean(regime.descripcion),
    "hacienda.taxRegimeCode": clean(regime.codigo),
    "hacienda.delinquent": yesNo(situation.moroso),
    "hacienda.nonFiler": yesNo(situation.omiso),
    "hacienda.taxOffice": clean(situation.administracionTributaria),
    "hacienda.mainActivityCode": clean(mainActivity.codigo),
    "hacienda.mainActivity": clean(mainActivity.descripcion),
    "hacienda.activityCodes": activities.length > 0 ? activities.map((x) => clean(x.codigo)).join("; ") : null,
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
