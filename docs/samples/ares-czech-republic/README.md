# ARES company lookup, Czech Republic (REST API enricher V2)

`ares-process-script.js` is a V2 Process Script that looks up an organization's Czech
identification number (IČO) in ARES, the Administrative Register of Economic Subjects run by the
Czech Ministry of Finance, and adds `ares.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › ARES (Czech Republic)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/ares-czech-republic).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/AresProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
