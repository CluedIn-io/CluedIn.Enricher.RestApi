# National Court Register (KRS) company lookup, Poland (REST API enricher V2)

`krs-process-script.js` is a V2 Process Script that looks up an organization's KRS number in the
Polish National Court Register (Krajowy Rejestr Sądowy), using the Ministry of Justice's open KRS
API, and adds `krs.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › National Court Register (Poland)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/krs-poland).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/KrsProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
