# OrgBook BC company lookup, Canada (British Columbia) (REST API enricher V2)

`orgbook-process-script.js` is a V2 Process Script that looks up an organization's British
Columbia registration number in OrgBook BC, the Province of British Columbia's public directory of
BC Corporate Registry registrations, and adds `orgbook.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › OrgBook BC (Canada, British Columbia)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/orgbook-british-columbia).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/OrgbookProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
