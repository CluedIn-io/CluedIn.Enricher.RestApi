# Texas Comptroller franchise taxpayer lookup, United States (REST API enricher V2)

`texas-process-script.js` is a V2 Process Script that looks up an organization's 11-digit Texas
taxpayer number in the Texas Comptroller of Public Accounts' list of active franchise taxpayers,
published on the Texas Open Data Portal (data.texas.gov), and adds `texas.*` properties to the
golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Texas Comptroller (United States)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/comptroller-texas).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/TexasProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
