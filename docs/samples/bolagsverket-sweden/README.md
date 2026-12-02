# Bolagsverket company lookup, Sweden (REST API enricher V2)

`bolagsverket-process-script.js` is a V2 Process Script that looks up an organization's Swedish
organisation number with the Swedish Companies Registration Office's (Bolagsverket) free API for
high-value datasets (Värdefulla datamängder) and adds `bolagsverket.*` properties to the golden
record. It needs free OAuth2 client credentials from Bolagsverket's API portal.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Bolagsverket (Sweden)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/bolagsverket-sweden).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/BolagsverketProcessScriptTests.cs` runs it with the
same script engine, limits and result handling as the enricher, so a change to the enricher that
breaks the script fails the build. The documentation page shows the same script; when you change
it here, update the page in CluedIn-io/CluedIn.Documentation too.
