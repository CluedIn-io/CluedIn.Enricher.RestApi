# ANAF taxpayer lookup, Romania (REST API enricher V2)

`anaf-process-script.js` is a V2 Process Script that looks up an organization's Romanian fiscal
code (CUI/CIF) with the tax agency ANAF's free web service (PlatitorTvaRest v9) and adds `anaf.*`
properties to the golden record, including the trade register number. It is the tax agency's
register, not the National Trade Register Office (ONRC), which has no free API.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › ANAF (Romania)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/anaf-romania).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/AnafProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
