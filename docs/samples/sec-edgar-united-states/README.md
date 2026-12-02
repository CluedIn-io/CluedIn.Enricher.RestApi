# SEC EDGAR company lookup, United States (REST API enricher V2)

`edgar-process-script.js` is a V2 Process Script that looks up an organization's CIK (Central
Index Key) in the U.S. Securities and Exchange Commission's EDGAR submissions API and adds
`edgar.*` properties to the golden record. EDGAR covers companies that file with the SEC (mostly
public companies), not every US business.

Before using it, set `USER_AGENT` at the top of the script to your company name and a contact
e-mail address, as the SEC requires.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › SEC EDGAR (United States)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/sec-edgar-united-states).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/EdgarProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
