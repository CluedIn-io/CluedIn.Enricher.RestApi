# Court Register company lookup, Croatia (REST API enricher V2)

`sudreg-process-script.js` is a V2 Process Script that looks up an organization's OIB or MBS in
the Croatian Court Register's (Sudski registar) open data API and adds `sudreg.*` properties to
the golden record. It needs free OAuth2 client credentials from https://sudreg-data.gov.hr/.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Court Register (Croatia)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/sudreg-croatia).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/SudregProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that
breaks the script fails the build. The documentation page shows the same script; when you change
it here, update the page in CluedIn-io/CluedIn.Documentation too.
