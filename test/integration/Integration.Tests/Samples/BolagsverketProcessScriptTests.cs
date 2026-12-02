using System.Collections.Generic;
using System.Linq;
using CluedIn.ExternalSearch.Providers.RestApi.Models;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Bolagsverket sample Process Script (docs/samples/bolagsverket-sweden) the same way the V2
/// REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class BolagsverketProcessScriptTests
{
    private const string Key = "organization.organisationNumber";
    private const string ApiUrl = "https://gw.api.bolagsverket.se/vardefulla-datamangder/v1/organisationer";
    private const string TokenUrl = "https://portal.api.bolagsverket.se/oauth2/token";
    private const string ClientIdAndSecret = "client-id:client-secret";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.bolagsverket-process-script.js");

    // The "aktiebolag" example response from Bolagsverket's OpenAPI specification for the API
    private const string Company = """
        {
          "organisationer": [{
            "organisationsidentitet": { "identitetsbeteckning": "5299999994" },
            "namnskyddslopnummer": null,
            "organisationsnamn": {
              "organisationsnamnLista": [
                { "registreringsdatum": "2020-03-15", "namn": "Cykelbolaget AB", "organisationsnamntyp": { "kod": "FORETAGSNAMN", "klartext": "Företagsnamn" }, "verksamhetsbeskrivningSarskiltForetagsnamn": null },
                { "registreringsdatum": "2024-03-15", "namn": "Mopedbolaget AB", "organisationsnamntyp": { "kod": "SARSKILT_FORETAGSNAMN", "klartext": "Särskilt företagsnam" }, "verksamhetsbeskrivningSarskiltForetagsnamn": "Att bedriva handel med mopeder." },
                { "organisationsnamntyp": { "kod": "FORETAGSNAMN_PA_FRAMMANDE_SPRAK", "klartext": "Företagsnamn på främmande språk" }, "namn": "Bicycle expert", "registreringsdatum": "2020-04-01", "verksamhetsbeskrivningSarskiltForetagsnamn": null }
              ],
              "fel": null, "dataproducent": "Bolagsverket"
            },
            "registreringsland": { "kod": "SE-LAND", "klartext": "Sverige" },
            "organisationsform": { "kod": "AB", "klartext": "Aktiebolag", "fel": null, "dataproducent": "Bolagsverket" },
            "reklamsparr": { "kod": "JA", "fel": null, "dataproducent": "SCB" },
            "juridiskForm": { "kod": "49", "klartext": "Övriga aktiebolag", "fel": null, "dataproducent": "SCB" },
            "verksamOrganisation": { "kod": "NEJ", "fel": null, "dataproducent": "SCB" },
            "postadressOrganisation": {
              "postadress": { "postnummer": "12345", "utdelningsadress": "Jobbstigen 2", "land": "Sverige", "coAdress": "C/o Annat företag", "postort": "Grönköping" },
              "fel": null, "dataproducent": "SCB"
            },
            "verksamhetsbeskrivning": { "fel": null, "dataproducent": "Bolagsverket", "beskrivning": "Bedriva handel med cyklar och tillbehör till cyklar" },
            "organisationsdatum": { "registreringsdatum": "2000-01-23", "fel": null, "dataproducent": "Bolagsverket", "infortHosScb": "2000-02-03" },
            "avregistreradOrganisation": { "avregistreringsdatum": "2023-05-05T00:00:00.000+00:00", "fel": null, "dataproducent": "Bolagsverket" },
            "avregistreringsorsak": { "kod": "LIAV", "fel": null, "dataproducent": "Bolagsverket", "klartext": "Likvidation" },
            "pagandeAvvecklingsEllerOmstruktureringsforfarande": {
              "pagandeAvvecklingsEllerOmstruktureringsforfarandeLista": [
                { "kod": "KK", "klartext": "Konkurs", "fromDatum": "2024-01-26T00:00:00.000+00:00" },
                { "kod": "LI", "klartext": "Likvidation", "fromDatum": "2024-05-26T00:00:00.000+00:00" }
              ],
              "fel": null, "dataproducent": "Bolagsverket"
            },
            "naringsgrenOrganisation": {
              "fel": null, "dataproducent": "Bolagsverket",
              "sni": [
                { "kod": "47642", "klartext": "Specialiserad butikshandel med cyklar" },
                { "kod": "45400", "klartext": "EU-mopeder, reservdelar och tillbehör, handel med" }
              ]
            }
          }]
        }
        """;

    // An active company with only the basic sections, as returned for most companies
    private static string ActiveCompany(string number = "5560160680") => $$"""
        {
          "organisationer": [{
            "organisationsidentitet": { "identitetsbeteckning": "{{number}}", "typ": { "kod": "ORGANISATIONSNUMMER", "klartext": "n/a" } },
            "organisationsnamn": { "organisationsnamnLista": [{ "namn": "Telefonaktiebolaget L M Ericsson", "organisationsnamntyp": { "kod": "FORETAGSNAMN", "klartext": "n/a" }, "registreringsdatum": "1918-06-18" }], "fel": null },
            "organisationsform": { "kod": "AB", "klartext": "Aktiebolag", "fel": null },
            "verksamOrganisation": { "kod": "JA", "fel": null },
            "reklamsparr": null,
            "avregistreradOrganisation": null,
            "postadressOrganisation": { "postadress": { "postnummer": "16483", "utdelningsadress": "Torshamnsgatan 21", "land": "Sverige", "coAdress": null, "postort": "STOCKHOLM" }, "fel": null },
            "verksamhetsbeskrivning": { "beskrivning": "\\n   Bolaget skall bedriva utveckling av telekommunikation.", "fel": null }
          }]
        }
        """;

    /// <summary>Answers the token endpoint with a new token each time, and the API with <paramref name="api"/>.</summary>
    private static FakeHttp Http(System.Func<SentRequest, ResponseDto> api)
    {
        var tokens = 0;
        return new FakeHttp(r => r.Url == TokenUrl
            ? Ok($$"""{ "access_token": "token-{{++tokens}}", "scope": "vardefulla-datamangder:read", "token_type": "Bearer", "expires_in": 3600 }""")
            : api(r));
    }

    [Fact]
    public void RegisteredCompany_GetsTokenThenReturnsBolagsverketProperties()
    {
        var http = Http(_ => Ok(Company));

        var results = Run(Script, http, Values((Key, "5299999994")), apiKey: ClientIdAndSecret);

        Assert.Equal(2, http.Requests.Count);
        var tokenRequest = http.Requests[0];
        Assert.Equal("POST", tokenRequest.Method);
        Assert.Equal("application/x-www-form-urlencoded", tokenRequest.Header("Content-Type"));
        Assert.Equal("grant_type=client_credentials&client_id=client-id&client_secret=client-secret&scope=vardefulla-datamangder%3Aread", (string)tokenRequest.Body);

        var apiRequest = http.Requests[1];
        Assert.Equal(ApiUrl, apiRequest.Url);
        Assert.Equal("POST", apiRequest.Method);
        Assert.Equal("Bearer token-1", apiRequest.Header("Authorization"));
        Assert.Equal("5299999994", (string)apiRequest.Body["identitetsbeteckning"]);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["bolagsverket.organisationNumber"] = "5299999994",
            ["bolagsverket.name"] = "Cykelbolaget AB",
            ["bolagsverket.otherNames"] = "Mopedbolaget AB; Bicycle expert",
            ["bolagsverket.organisationForm"] = "Aktiebolag",
            ["bolagsverket.organisationFormCode"] = "AB",
            ["bolagsverket.legalForm"] = "Övriga aktiebolag",
            ["bolagsverket.legalFormCode"] = "49",
            ["bolagsverket.registrationDate"] = "2000-01-23",
            ["bolagsverket.businessDescription"] = "Bedriva handel med cyklar och tillbehör till cyklar",
            ["bolagsverket.industryCode"] = "47642",
            ["bolagsverket.industry"] = "Specialiserad butikshandel med cyklar",
            ["bolagsverket.industryCodes"] = "47642; 45400",
            ["bolagsverket.postalAddress"] = "C/o Annat företag, Jobbstigen 2, 12345 Grönköping",
            ["bolagsverket.postalCode"] = "12345",
            ["bolagsverket.city"] = "Grönköping",
            ["bolagsverket.registrationCountry"] = "Sverige",
            ["bolagsverket.active"] = "False",
            ["bolagsverket.advertisingBlocked"] = "True",
            ["bolagsverket.deregistered"] = "True",
            ["bolagsverket.deregistrationDate"] = "2023-05-05",
            ["bolagsverket.deregistrationReason"] = "Likvidation",
            ["bolagsverket.ongoingProceedings"] = "Konkurs; Likvidation",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["bolagsverket.registrationDate"]);
        Assert.IsType<string>(result.Data["bolagsverket.deregistrationDate"]);
    }

    [Fact]
    public void ActiveCompany_LeavesOutMissingValues()
    {
        var http = Http(_ => Ok(ActiveCompany()));

        var result = Assert.Single(Run(Script, http, Values((Key, "556016-0680")), apiKey: ClientIdAndSecret));

        Assert.Equal(new Dictionary<string, string>
        {
            ["bolagsverket.organisationNumber"] = "5560160680",
            ["bolagsverket.name"] = "Telefonaktiebolaget L M Ericsson",
            ["bolagsverket.organisationForm"] = "Aktiebolag",
            ["bolagsverket.organisationFormCode"] = "AB",
            ["bolagsverket.businessDescription"] = "Bolaget skall bedriva utveckling av telekommunikation.",
            ["bolagsverket.postalAddress"] = "Torshamnsgatan 21, 16483 STOCKHOLM",
            ["bolagsverket.postalCode"] = "16483",
            ["bolagsverket.city"] = "STOCKHOLM",
            ["bolagsverket.active"] = "True",
        }, Stringify(result.Data));
    }

    [Theory]
    [InlineData("5560160680")]
    [InlineData("556016-0680")]
    [InlineData(" 556016 0680 ")]
    [InlineData("16556016-0680")]
    [InlineData("165560160680")]
    [InlineData("SE556016068001")]
    [InlineData("se 5560160680 01")]
    public void NormalisesOrganisationNumber(string number)
    {
        var http = Http(_ => Ok(ActiveCompany()));

        Run(Script, http, Values((Key, number)), apiKey: ClientIdAndSecret);

        Assert.Equal("5560160680", (string)http.Requests.Single(r => r.Url == ApiUrl).Body["identitetsbeteckning"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("5560160681")] // wrong check digit
    [InlineData("194009272719")] // personal identity number (sole trader)
    [InlineData("4001011234")] // third digit below 2: a personal identity number
    [InlineData("NO923609016")]
    public void NoValidOrganisationNumber_ReturnsNoResultWithoutCallingTheApi(string number)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, number)), apiKey: ClientIdAndSecret);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("client-id-only")]
    [InlineData(":secret")]
    [InlineData("client-id:")]
    public void NoCredentials_ReturnsNoResultWithoutCallingTheApi(string apiKey)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, "5560160680")), apiKey: apiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    // Observed from the real token endpoint with an unknown client ID
    [InlineData("Unauthorized", """{ "error_description": "A valid OAuth client could not be found for client_id: dummy", "error": "invalid_client" }""")]
    [InlineData("BadRequest", """{ "error": "invalid_scope" }""")]
    public void RejectedClientIdAndSecret_FailsTheRecord(string httpStatus, string content)
    {
        var http = new FakeHttp(r => r.Url == TokenUrl ? Respond(httpStatus, content) : Ok(ActiveCompany()));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "5560160680")), apiKey: ClientIdAndSecret));

        Assert.Contains("rejected the client ID and secret in the API Key field", ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
        Assert.Single(http.Requests);
    }

    [Theory]
    // Observed from the real gateway with a token it doesn't accept (HTTP 500, WSO2 code 900900)
    [InlineData("InternalServerError", """{ "code": "900900", "message": "Unclassified Authentication Failure", "description": "Access failure for API: /vardefulla-datamangder/v1, version: v1 status: (900900) - Unclassified Authentication Failure" }""")]
    [InlineData("Unauthorized", """{ "type": "about:blank", "instance": "client.error", "status": 401, "title": "Unauthorized", "detail": "Anroparen saknar giltiga autentiseringsuppgifter." }""")]
    [InlineData("Forbidden", """{ "type": "about:blank", "instance": "client.error", "status": 403, "title": "Forbidden", "detail": "Anroparen saknar behörighet till resursen." }""")]
    public void RejectedAccessToken_GetsNewTokenOnceThenFailsTheRecord(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "5560160680")), apiKey: ClientIdAndSecret));

        Assert.Contains("rejected the credentials in the API Key field", ex.Message);
        Assert.Equal(new[] { TokenUrl, ApiUrl, TokenUrl, ApiUrl }, http.Requests.Select(r => r.Url));
    }

    [Fact]
    public void ExpiredCachedToken_IsReplacedOnce()
    {
        var http = Http(r => r.Header("Authorization") == "Bearer token-1"
            ? Respond("Unauthorized", """{ "code": "900901", "message": "Invalid Credentials" }""")
            : Ok(ActiveCompany()));

        var result = Assert.Single(Run(Script, http, Values((Key, "5560160680")), apiKey: ClientIdAndSecret));

        Assert.Equal("Telefonaktiebolaget L M Ericsson", result.Data["bolagsverket.name"].ToString());
        Assert.Equal("Bearer token-2", http.Requests[3].Header("Authorization"));
    }

    [Fact]
    public void Token_IsReusedForTheNextRecord()
    {
        var http = Http(r => Ok(ActiveCompany((string)r.Body["identitetsbeteckning"])));
        var cache = new FakeCache();

        Run(Script, http, Values((Key, "5560160680")), cache, ClientIdAndSecret);
        Run(Script, http, Values((Key, "5299999994")), cache, ClientIdAndSecret);

        Assert.Single(http.Requests, r => r.Url == TokenUrl);
        Assert.All(http.Requests.Where(r => r.Url == ApiUrl), r => Assert.Equal("Bearer token-1", r.Header("Authorization")));
    }

    [Theory]
    [InlineData("BadRequest", """{ "type": "about:blank", "instance": "client.error", "status": 400, "title": "Bad Request", "detail": "Identitetsbeteckning har ogiltig kontrollsiffra." }""")]
    [InlineData("NotFound", """{ "status": 404, "title": "Not Found" }""")]
    [InlineData("InternalServerError", """{ "status": 500, "title": "Internal Server Error" }""")]
    [InlineData("OK", """{ "organisationer": [] }""")]
    [InlineData("OK", """{ "organisationer": [{ "organisationsidentitet": { "identitetsbeteckning": "5299999994" }, "organisationsnamn": { "organisationsnamnLista": [{ "namn": "OTHER AB" }] } }] }""")]
    [InlineData("OK", "not json")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "5560160680")), cache, ClientIdAndSecret));
        Assert.Empty(Run(Script, http, Values((Key, "5560160680")), cache, ClientIdAndSecret));

        Assert.Equal(2, http.Requests.Count(r => r.Url == ApiUrl));
    }

    [Fact]
    public void NameSourceUnavailable_ReturnsNoResult()
    {
        // From the "fel-från-en-uppgiftskälla" example in Bolagsverket's specification
        var http = Http(_ => Ok("""
            { "organisationer": [{
              "organisationsidentitet": null,
              "organisationsnamn": { "dataproducent": "Bolagsverket", "fel": { "felBeskrivning": "Uppkoppling mot Bolagsverket misslyckades. Efterfrågade uppgifter kunde inte hämtas.", "typ": "OTILLGANGLIG_UPPGIFTSKALLA" }, "organisationsnamnLista": null }
            }] }
            """));

        Assert.Empty(Run(Script, http, Values((Key, "5560160680")), apiKey: ClientIdAndSecret));
    }

    [Fact]
    public void OneSourceUnavailable_ReturnsTheOtherValuesWithoutCachingThem()
    {
        var partial = ActiveCompany().Replace(
            "\"postadressOrganisation\": { \"postadress\": { \"postnummer\": \"16483\", \"utdelningsadress\": \"Torshamnsgatan 21\", \"land\": \"Sverige\", \"coAdress\": null, \"postort\": \"STOCKHOLM\" }, \"fel\": null }",
            "\"postadressOrganisation\": { \"postadress\": null, \"fel\": { \"felBeskrivning\": \"Uppkoppling mot SCB misslyckades.\", \"typ\": \"OTILLGANGLIG_UPPGIFTSKALLA\" } }");
        Assert.NotEqual(ActiveCompany(), partial);
        var http = Http(_ => Ok(partial));
        var cache = new FakeCache();

        var result = Assert.Single(Run(Script, http, Values((Key, "5560160680")), cache, ClientIdAndSecret));
        Run(Script, http, Values((Key, "5560160680")), cache, ClientIdAndSecret);

        Assert.Equal("Telefonaktiebolaget L M Ericsson", result.Data["bolagsverket.name"].ToString());
        Assert.False(result.Data.ContainsKey("bolagsverket.postalAddress"));
        Assert.Equal(2, http.Requests.Count(r => r.Url == ApiUrl));
    }

    [Theory]
    [InlineData("TooManyRequests", "")]
    // WSO2 throttling ("Message throttled out")
    [InlineData("ServiceUnavailable", """{ "code": "900800", "message": "Message throttled out" }""")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "5560160680")), apiKey: ClientIdAndSecret));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void TokenEndpointUnavailable_ReturnsNoResult()
    {
        var http = new FakeHttp(r => r.Url == TokenUrl ? Respond("ServiceUnavailable", "<html>down</html>") : Ok(ActiveCompany()));

        Assert.Empty(Run(Script, http, Values((Key, "5560160680")), apiKey: ClientIdAndSecret));
        Assert.Single(http.Requests);
    }

    [Fact]
    public void SameNumberAgain_UsesCachedAnswer()
    {
        var http = Http(_ => Ok(ActiveCompany()));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "5560160680")), cache, ClientIdAndSecret);
        var second = Run(Script, http, Values((Key, "556016-0680")), cache, ClientIdAndSecret);

        Assert.Single(http.Requests, r => r.Url == ApiUrl);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [Key], ClientIdAndSecret);

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
