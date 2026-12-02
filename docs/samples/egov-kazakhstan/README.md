# Legal entities register lookup, Kazakhstan (REST API enricher V2)

`egov-kz-process-script.js` is a V2 Process Script that looks up a Kazakh business identification number
(BIN) in the Ministry of Justice's register of legal entities on the data.egov.kz open data portal and adds `kzegov.*`
properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › data.egov.kz legal entities (Kazakhstan)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/egov-kazakhstan).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/EgovKzProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
