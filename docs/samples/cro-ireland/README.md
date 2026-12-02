# Companies Registration Office company lookup, Ireland (REST API enricher V2)

`cro-process-script.js` is a V2 Process Script that looks up an organization's Irish company
number in the Companies Registration Office (CRO) register by using CRO Open Services, and adds
`cro.*` properties to the golden record. It needs a CRO Open Services API key.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Companies Registration Office (Ireland)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/cro-ireland).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/CroProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
