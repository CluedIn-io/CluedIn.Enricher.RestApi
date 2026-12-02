# CBRIS company lookup, Mauritius (REST API enricher V2)

`cbris-process-script.js` is a V2 Process Script that looks up an organization's Mauritian Business
Registration Number (BRN) in the Companies and Businesses Registration Integrated System (CBRIS)
by using the paid CBRIS-Search-Basic-API on the MNS API Mall and adds `cbris.*` properties to the
golden record. It needs an API Mall consumer key and secret.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › CBRIS (Mauritius)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/cbris-mauritius).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/CbrisProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
