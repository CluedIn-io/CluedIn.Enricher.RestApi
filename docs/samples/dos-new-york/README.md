# New York Department of State corporation lookup, United States (REST API enricher V2)

`newyork-process-script.js` is a V2 Process Script that looks up an organization's New York
DOS ID in the Department of State's active corporations data on data.ny.gov (dataset
`n9v6-gdp6`) and adds `newyork.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › New York Department of State (United States)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/dos-new-york).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/NewYorkProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
