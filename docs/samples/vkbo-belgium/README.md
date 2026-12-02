# VKBO company lookup, Belgium (Flanders) (REST API enricher V2)

`vkbo-process-script.js` is a V2 Process Script that looks up an organization's Belgian enterprise
number in the VKBO, the Flemish Government's copy of the Crossroads Bank for Enterprises (KBO/BCE),
and adds `vkbo.*` properties to the golden record. **Only active legal entities with an address in
Flanders are included**; enterprises in Brussels or Wallonia get no result.

The settings, the properties it adds, a sample request and response, how it handles errors, and
its limitations are documented in one place, the user documentation:
[REST API enricher samples › VKBO (Belgium, Flanders)](https://documentation.cluedin.net/govern/rest-api-enricher-samples/vkbo-belgium).

This folder is the tested copy of the script.
`test/integration/Integration.Tests/Samples/VkboProcessScriptTests.cs` runs it with the same
script engine, limits and result handling as the enricher, so a change to the enricher that breaks
the script fails the build. The documentation page shows the same script; when you change it here,
update the page in CluedIn-io/CluedIn.Documentation too.
