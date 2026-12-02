# Colorado Secretary of State business entity lookup, United States (REST API enricher V2)

`colorado-process-script.js` is a V2 Process Script that looks up an organization's Colorado
entity ID in the Colorado Secretary of State's business entity data on data.colorado.gov
(dataset `4ykn-tg5h`) and adds `colorado.*` properties to the golden record.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › Colorado Secretary of State (United States)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/sos-colorado).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/ColoradoProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
