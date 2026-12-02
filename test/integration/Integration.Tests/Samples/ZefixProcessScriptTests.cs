using System;
using System.Collections.Generic;
using System.Text;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Zefix sample Process Script (docs/samples/zefix-switzerland) the same way the V2 REST
/// API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class ZefixProcessScriptTests
{
    private const string Key = "organization.uid";
    private const string Url = "https://www.zefix.admin.ch/ZefixPublicREST/api/v1/company/uid/";
    private const string ApiKey = "zefix-user:zefix-password";

    private static readonly string ExpectedAuthorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ApiKey));

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.zefix-process-script.js");

    // Illustrative: the CompanyFull schema of the Zefix PublicREST OpenAPI document, with values
    // from Zefix's public web search for CHE-105.909.036. Nestlé is registered with two head
    // offices, so the UID lookup returns two entries.
    private const string Nestle = """
        [
          {
            "name": "Nestlé S.A.",
            "ehraid": 126288,
            "uid": "CHE105909036",
            "chid": "CH55000672935",
            "legalSeatId": 5890,
            "legalSeat": "Vevey",
            "registryOfCommerceId": 550,
            "legalForm": {
              "id": 3,
              "uid": "0106",
              "name": { "de": "Aktiengesellschaft", "fr": "Société anonyme", "it": "Società anonima", "en": "Corporation" },
              "shortName": { "de": "AG", "fr": "SA", "it": "SA", "en": "AG" }
            },
            "status": "ACTIVE",
            "sogcDate": "2026-12-01",
            "translation": ["Nestlé AG", "Nestlé Ltd."],
            "purpose": "La participation à des entreprises industrielles, de services, commerciales et financières en Suisse et à l'étranger.",
            "address": { "organisation": "Nestlé S.A.", "careOf": "", "street": "Avenue Nestlé", "houseNumber": "55", "addon": "", "poBox": "", "city": "Vevey", "swissZipCode": "1800" },
            "canton": "VD",
            "cantonalExcerptWeb": "https://prestations.vd.ch/pub/101266/extract?lang=FR&companyOfsUid=CHE-105.909.036"
          },
          {
            "name": "Nestlé AG",
            "ehraid": 126286,
            "uid": "CHE105909036",
            "chid": "CH17030010013",
            "legalSeat": "Cham",
            "status": "ACTIVE",
            "canton": "ZG"
          }
        ]
        """;

    [Fact]
    public void RegisteredCompany_GetsCompanyAndReturnsZefixProperties()
    {
        var http = new FakeHttp(_ => Ok(Nestle));

        var results = Run(Script, http, Values((Key, "CHE-105.909.036")), apiKey: ApiKey);

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "CHE105909036", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Equal(ExpectedAuthorization, request.Header("Authorization"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["zefix.uid"] = "CHE-105.909.036",
            ["zefix.name"] = "Nestlé S.A.",
            ["zefix.nameTranslations"] = "Nestlé AG; Nestlé Ltd.",
            ["zefix.legalForm"] = "Corporation",
            ["zefix.legalFormCode"] = "0106",
            ["zefix.status"] = "ACTIVE",
            ["zefix.legalSeat"] = "Vevey",
            ["zefix.canton"] = "VD",
            ["zefix.address"] = "Avenue Nestlé 55, 1800 Vevey",
            ["zefix.city"] = "Vevey",
            ["zefix.postalCode"] = "1800",
            ["zefix.purpose"] = "La participation à des entreprises industrielles, de services, commerciales et financières en Suisse et à l'étranger.",
            ["zefix.chid"] = "CH55000672935",
            ["zefix.ehraid"] = "126288",
            ["zefix.lastPublicationDate"] = "2026-12-01",
            ["zefix.excerptUrl"] = "https://prestations.vd.ch/pub/101266/extract?lang=FR&companyOfsUid=CHE-105.909.036",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["zefix.lastPublicationDate"]);
    }

    [Fact]
    public void SeveralEntries_PrefersTheActiveOne()
    {
        var http = new FakeHttp(_ => Ok("""
            [
              { "name": "Old Name AG", "uid": "CHE105909036", "status": "CANCELLED", "deletionDate": "2020-01-31" },
              { "name": "New Name AG", "uid": "CHE105909036", "status": "ACTIVE" }
            ]
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "CHE105909036")), apiKey: ApiKey));

        Assert.Equal("New Name AG", result.Data["zefix.name"]);
    }

    [Fact]
    public void DeletedCompany_StoresStatusAndDeletionDate_AndAcceptsASingleObject()
    {
        var http = new FakeHttp(_ => Ok("""
            {
              "name": "Beispiel GmbH in Liquidation",
              "uid": "CHE105909036",
              "status": "CANCELLED",
              "deletionDate": "2024-03-09",
              "capitalNominal": "20000",
              "capitalCurrency": "CHF",
              "legalForm": { "uid": "0107", "name": { "de": "Gesellschaft mit beschränkter Haftung" } },
              "address": { "careOf": "c/o Muster Treuhand", "street": "Bahnhofstrasse", "houseNumber": "1", "town": "Zürich", "swissZipCode": "8001" }
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "CHE105909036")), apiKey: ApiKey));

        Assert.Equal(new Dictionary<string, string>
        {
            ["zefix.uid"] = "CHE-105.909.036",
            ["zefix.name"] = "Beispiel GmbH in Liquidation",
            // No English name, so the German one is used
            ["zefix.legalForm"] = "Gesellschaft mit beschränkter Haftung",
            ["zefix.legalFormCode"] = "0107",
            ["zefix.status"] = "CANCELLED",
            ["zefix.address"] = "c/o Muster Treuhand, Bahnhofstrasse 1, 8001 Zürich",
            ["zefix.city"] = "Zürich",
            ["zefix.postalCode"] = "8001",
            ["zefix.capital"] = "20000 CHF",
            ["zefix.deletionDate"] = "2024-03-09",
        }, Stringify(result.Data));
    }

    [Theory]
    [InlineData("CHE-105.909.036")]
    [InlineData("CHE105909036")]
    [InlineData("che-105.909.036")]
    [InlineData("CHE-105.909.036 MWST")]
    [InlineData("CHE-105.909.036 TVA")]
    [InlineData("CHE 105 909 036")]
    [InlineData("105909036")]
    public void NormalisesUid(string uid)
    {
        var http = new FakeHttp(_ => Ok(Nestle));

        Run(Script, http, Values((Key, uid)), apiKey: ApiKey);

        Assert.Equal(Url + "CHE105909036", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CHE-105.909.037")] // wrong check digit
    [InlineData("CHE-900.000.001")] // check digit would be 10, which no UID has
    [InlineData("CHE-105.909")]
    [InlineData("CH-550-0067293-5")] // CH-ID, not a UID
    [InlineData("DE123456789")]
    public void NoValidUid_ReturnsNoResultWithoutCallingTheApi(string uid)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, uid)), apiKey: ApiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("only-a-username")]
    [InlineData(":password")]
    [InlineData("username:")]
    public void NoCredentials_ReturnsNoResultWithoutCallingTheApi(string apiKey)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, "CHE105909036")), apiKey: apiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("NotFound", """{ "error": { "type": "NOT_FOUND", "message": "No company found" } }""")]
    [InlineData("BadRequest", """{ "error": { "type": "INVALID_REQUEST_DATA", "message": "Invalid UID" } }""")]
    [InlineData("InternalServerError", """{ "error": { "type": "INTERNAL_SERVER_ERROR", "message": "" } }""")]
    [InlineData("OK", "[]")]
    [InlineData("OK", "not json")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "CHE105909036")), cache, ApiKey));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same UID calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "CHE105909036")), cache, ApiKey));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("Unauthorized")]
    [InlineData("Forbidden")]
    public void CredentialsRejected_ThrowsErrorThatIsNotRetried(string httpStatus)
    {
        // Zefix answers 401 with an empty body and WWW-Authenticate: Basic realm="ZefixPublicREST"
        var http = new FakeHttp(_ => Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "CHE105909036")), apiKey: "wrong:wrong"));

        Assert.Contains("rejected the credentials", ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("TooManyRequests")]
    [InlineData("ServiceUnavailable")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "CHE105909036")), apiKey: ApiKey));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameUidAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Nestle));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "CHE-105.909.036")), cache, ApiKey);
        var second = Run(Script, http, Values((Key, "CHE105909036 MWST")), cache, ApiKey);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [Key], ApiKey);

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
