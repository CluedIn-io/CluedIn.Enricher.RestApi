# Recherche d'entreprises company lookup, France (REST API enricher V2)

`sirene-process-script.js` is a V2 Process Script that looks up an organization's French SIREN
number in the French government's open Recherche d'entreprises API (Sirene directory and national
company register) and adds `sirene.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Recherche d'entreprises (France)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/recherche-entreprises-france).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/SireneProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
