// REST API enricher (V2) - Belgian (Flemish) company lookup in the VKBO
//
// Looks up a golden record's Belgian enterprise number (ondernemingsnummer / numéro
// d'entreprise) in the VKBO (Verrijkte KruispuntBank Ondernemingen), the Flemish Government's
// copy of the national Crossroads Bank for Enterprises (KBO/BCE), using its OGC API Features
// service (https://geo.api.vlaanderen.be/VKBO/ogc/features), and adds the result to the golden
// record as vkbo.* properties:
//
//   vkbo.enterpriseNumber      10-digit enterprise number that was looked up
//   vkbo.name                  registered name (maatschappelijke naam)
//   vkbo.commercialName        commercial name
//   vkbo.abbreviation          abbreviated name
//   vkbo.enterpriseType        type of enterprise, for example Rechtspersoon
//   vkbo.legalForm             legal form, for example Naamloze vennootschap
//   vkbo.legalSituation        legal situation, for example Normale toestand
//   vkbo.startDate             start date of the enterprise (YYYY-MM-DD)
//   vkbo.address               registered address on one line
//   vkbo.postalCode            postal code of the registered address
//   vkbo.municipality          municipality of the registered address
//   vkbo.nisCode               NIS code of the municipality
//   vkbo.latitude              latitude of the address (WGS 84)
//   vkbo.longitude             longitude of the address (WGS 84)
//   vkbo.phone                 phone number
//   vkbo.email                 email address
//   vkbo.mainActivityCode      main activity (NACE-BEL) for VAT purposes, for example 47110
//   vkbo.mainActivity          description of that activity (Dutch)
//   vkbo.naceVersion           NACE-BEL version of that code, for example 2025
//   vkbo.employerActivityCode  main activity (NACE-BEL) for social security (RSZ) purposes
//   vkbo.employerActivity      description of that activity (Dutch)
//   vkbo.employeeClass         number-of-employees class, for example 20 tot 49
//   vkbo.annualAccountsUrl     link to the enterprise's annual accounts at the National Bank of Belgium
//
// The VKBO only contains active legal entities with an address in Flanders (the Flemish
// Region). Enterprises in Brussels or Wallonia, natural persons (sole traders) and stopped
// enterprises get no result.
//
// No API key is needed. See README.md next to this file for the enricher settings.
//
// A record gets no result (nothing is stored) when it has no valid enterprise number, when the
// enterprise isn't in the VKBO, or when the API can't answer.

// ---- Settings -------------------------------------------------------------------------

// Vocabulary key to read. Add the same key to the Vocabulary and Properties field.
const ENTERPRISE_NUMBER_KEY = "organization.enterpriseNumber";

const VKBO_URL = "https://geo.api.vlaanderen.be/VKBO/ogc/features/v1/collections/Vkbo/items";

// How long to reuse an answer for the same enterprise number. 0 turns caching off.
const CACHE_MILLISECONDS = 24 * 60 * 60 * 1000;

// ---- Script ---------------------------------------------------------------------------

// The service ignores parameters it doesn't know and then returns unfiltered rows, so the
// query always uses the CQL filter and a small limit, and the script only accepts a row whose
// enterprise number matches.
const MAX_ROWS = 5;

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

// Accepts "0400378485", "0400.378.485", "BE 0400 378 485", "BE0400378485" and the old 9-digit
// form "400378485". Returns the 10 digits, or null when it isn't a valid enterprise number
// (starts with 0 or 1; the last two digits are 97 minus the first eight modulo 97).
function parseEnterpriseNumber(raw) {
  let digits = raw.toUpperCase().replace(/^BE/, "").replace(/[\s.\-\/]/g, "");
  if (/^\d{9}$/.test(digits)) {
    digits = "0" + digits;
  }
  if (!/^[01]\d{9}$/.test(digits)) {
    return null;
  }
  const check = 97 - (Number(digits.substring(0, 8)) % 97);
  return check === Number(digits.substring(8)) ? digits : null;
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

// VKBO dates are timestamps such as "1950-03-09T00:00:00Z"; 1900-01-01 and 9999-12-31 mean "none".
function dateOnly(value) {
  const text = clean(value);
  if (!text || !/^\d{4}-\d{2}-\d{2}/.test(text)) {
    return null;
  }
  const date = text.substring(0, 10);
  return date === "1900-01-01" || date === "9999-12-31" ? null : date;
}

function formatAddress(p) {
  const street = [clean(p.KBO_Straat), clean(p.KBO_Huisnr)].filter((x) => !!x).join(" ");
  const box = clean(p.KBO_Busnr);
  const line1 = street && box ? `${street} bus ${box}` : street;
  const line2 = [clean(p.KBO_Postcode), clean(p.KBO_Gemeente)].filter((x) => !!x).join(" ");
  const parts = [line1, line2].filter((x) => !!x);
  return parts.length > 0 ? parts.join(", ") : null;
}

function coordinate(geometry, index) {
  const coordinates = geometry && geometry.type === "Point" && Array.isArray(geometry.coordinates) ? geometry.coordinates : null;
  return coordinates && typeof coordinates[index] === "number" ? coordinates[index] : null;
}

// Calls the API. Returns the matching feature, or null when there's no answer to store.
function lookUp(enterpriseNumber) {
  const filter = stringEncoder.urlEncode(`Ondernemingsnr='${enterpriseNumber}'`);
  const apiResponse = http.send({
    url: `${VKBO_URL}?f=application%2Fgeo%2Bjson&limit=${MAX_ROWS}&filter-lang=cql-text&filter=${filter}`,
    method: "GET",
    headers: [{ Key: "Accept", Value: "application/geo+json" }],
  });

  const status = String(apiResponse.HttpStatus || "");
  const body = parseJson(apiResponse.Content);

  if (status === "TooManyRequests") {
    throw new Error("TooManyRequests - the VKBO service is busy, the record will be retried");
  }

  if (status === "OK" && body && Array.isArray(body.features)) {
    // Establishment units (vestigingseenheden) are in the same collection with their own
    // numbers, so only the enterprise itself matches.
    const features = body.features;
    for (let i = 0; i < features.length && i < MAX_ROWS; i++) {
      const p = features[i] && features[i].properties;
      if (p && clean(p.Ondernemingsnr) === enterpriseNumber && clean(p.Maatschappelijke_naam)) {
        return features[i];
      }
    }
    log(`The VKBO has no enterprise ${enterpriseNumber}. Only active legal entities with an address in Flanders are included.`);
    return null;
  }

  log(`The VKBO could not look up ${enterpriseNumber}. HTTP ${status}. ${String(apiResponse.Content || "").substring(0, 200)}`);
  return null;
}

function run() {
  const enterpriseNumber = parseEnterpriseNumber(getValue(ENTERPRISE_NUMBER_KEY));
  if (!enterpriseNumber) {
    // No valid enterprise number on this record (this is also what Test connection hits,
    // because it passes placeholder values instead of real ones).
    return [];
  }

  const cacheKey = `vkbo:${enterpriseNumber}`;
  const cached = CACHE_MILLISECONDS > 0 ? cache.get(cacheKey) : null;
  let feature = cached ? parseJson(String(cached)) : null;

  if (!feature) {
    feature = lookUp(enterpriseNumber);
    if (!feature) {
      return [];
    }
    if (CACHE_MILLISECONDS > 0) {
      cache.set(cacheKey, JSON.stringify(feature), CACHE_MILLISECONDS);
    }
  }

  const p = feature.properties || {};

  const data = {
    "vkbo.enterpriseNumber": enterpriseNumber,
    "vkbo.name": clean(p.Maatschappelijke_naam),
    "vkbo.commercialName": clean(p.Commerciele_naam),
    "vkbo.abbreviation": clean(p.Afgekorte_naam),
    "vkbo.enterpriseType": clean(p.Type_onderneming),
    "vkbo.legalForm": clean(p.Rechtsvorm),
    "vkbo.legalSituation": clean(p.Rechtstoestand),
    "vkbo.startDate": dateOnly(p.Startdatum),
    "vkbo.address": formatAddress(p),
    "vkbo.postalCode": clean(p.KBO_Postcode),
    "vkbo.municipality": clean(p.KBO_Gemeente),
    "vkbo.nisCode": clean(p.KBO_NISCODE),
    "vkbo.latitude": coordinate(feature.geometry, 1),
    "vkbo.longitude": coordinate(feature.geometry, 0),
    "vkbo.phone": clean(p.Telefoonnummer),
    "vkbo.email": clean(p.Email),
    "vkbo.mainActivityCode": clean(p.NACE_hoofdact_BTW),
    "vkbo.mainActivity": clean(p.Omschrijving_hoofdact_BTW),
    "vkbo.naceVersion": clean(p.NACE_versie_BTW),
    "vkbo.employerActivityCode": clean(p.NACE_hoofdact_RSZ),
    "vkbo.employerActivity": clean(p.Omschrijving_hoofdact_RSZ),
    "vkbo.employeeClass": clean(p.Personeelsklasse),
    "vkbo.annualAccountsUrl": clean(p.JAARREK_URL_NBB),
  };

  // Leave out values the VKBO didn't return, so they don't overwrite existing data with blanks.
  Object.keys(data).forEach((key) => {
    if (data[key] === null) {
      delete data[key];
    }
  });

  return [{ Data: data, Score: 100 }];
}

response = JSON.stringify(run());
