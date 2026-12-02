# Ministerio de Hacienda taxpayer lookup, Costa Rica (REST API enricher V2)

`hacienda-process-script.js` is a V2 Process Script that looks up an organization's Costa Rican
cédula jurídica in the taxpayer register of the Ministerio de Hacienda (the tax administration)
and adds `hacienda.*` properties to the golden record. It is the tax record, not the Registro
Nacional company record (the Registro Nacional has no public API).

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Ministerio de Hacienda (Costa Rica)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/hacienda-costa-rica).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/HaciendaProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
