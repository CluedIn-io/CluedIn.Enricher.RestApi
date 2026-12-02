# State Registration legal entity lookup, Mongolia (REST API enricher V2)

`burtgel-process-script.js` is a V2 Process Script that looks up a Mongolian legal entity register
number in the open data API of the General Authority for State Registration and adds `mnregister.*` properties to the
golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › State Registration (Mongolia)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/burtgel-mongolia).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/BurtgelProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
