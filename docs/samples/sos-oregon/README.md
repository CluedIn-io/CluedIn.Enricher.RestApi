# Oregon Secretary of State business lookup, United States (REST API enricher V2)

`oregon-process-script.js` is a V2 Process Script that looks up an organization's Oregon
registry number in the Secretary of State's active businesses data on data.oregon.gov (dataset
`tckn-sxa6`) and adds `oregon.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Oregon Secretary of State (United States)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/sos-oregon).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/OregonProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
