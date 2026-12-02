# Connecticut Business Registry lookup, United States (REST API enricher V2)

`connecticut-process-script.js` is a V2 Process Script that looks up an organization's
Connecticut business ID (account number) in the Secretary of the State's Business Master data on
data.ct.gov (dataset `n7gp-d28j`) and adds `connecticut.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Connecticut Secretary of the State (United States)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/sots-connecticut).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/ConnecticutProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
