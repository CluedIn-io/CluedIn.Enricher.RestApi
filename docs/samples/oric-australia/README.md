# ORIC Indigenous corporations lookup, Australia (REST API enricher V2)

`oric-process-script.js` is a V2 Process Script that looks up an Indigenous Corporation Number (ICN) in the
newest monthly extract of ORIC's register of Aboriginal and Torres Strait Islander corporations on data.gov.au and adds
`oric.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › ORIC Indigenous corporations (Australia)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/oric-australia).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/OricProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
