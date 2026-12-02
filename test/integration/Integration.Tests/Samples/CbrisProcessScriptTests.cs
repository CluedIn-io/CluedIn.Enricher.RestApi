using System.Collections.Generic;
using System.Linq;
using CluedIn.ExternalSearch.Providers.RestApi.Models;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the CBRIS (Mauritius) sample Process Script (docs/samples/cbris-mauritius) the same way the
/// V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class CbrisProcessScriptTests
{
    private const string Key = "organization.brn";
    private const string ApiUrl = "https://gateway-apimall.mns.mu/cbris-search-basic/basicCompanyDetails";
    private const string TokenUrl = "https://apimall.mns.mu/oauth2/token";
    private const string ConsumerKeyAndSecret = "consumer-key:consumer-secret";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.cbris-process-script.js");

    private static string UrlFor(string brn) => $"{ApiUrl}?searchCriteria=BRN&searchParam={brn}";

    // Illustrative: shaped like CompanySearchBasicResponse in the API's OpenAPI specification
    // (no real response is available without a paid subscription)
    private static string Company(string brn = "C07000001") => $$"""
        {
          "message": "SUCCESS",
          "organisationBasicInfo": {
            "companyDetails": {
              "orgNo": "{{brn}}",
              "orgFileNo": "C07000001",
              "orgName": "EXAMPLE TRADING LTD",
              "formerOrgName": "EXAMPLE LTD",
              "orgLastStaCd": "Live",
              "categoryDesc": "Domestic",
              "subCategoryDesc": "Company Limited by Shares",
              "orgTypeCd": "Private",
              "orgNatureCd": "Domestic",
              "orgIncorpDate": "2007-01-15",
              "defunctDate": "",
              "windingUpStatus": null,
              "companyAddress": "1 Example Street, Port Louis"
            },
            "officeBearersList": [{ "name": "A PERSON", "position": "DIRECTOR" }],
            "shareHoldersList": []
          }
        }
        """;

    /// <summary>Answers the token endpoint with a new token each time, and the API with <paramref name="api"/>.</summary>
    private static FakeHttp Http(System.Func<SentRequest, ResponseDto> api)
    {
        var tokens = 0;
        return new FakeHttp(r => r.Url == TokenUrl
            ? Ok($$"""{ "access_token": "token-{{++tokens}}", "scope": "default", "token_type": "Bearer", "expires_in": 3600 }""")
            : api(r));
    }

    [Fact]
    public void RegisteredCompany_GetsTokenThenReturnsCbrisProperties()
    {
        var http = Http(_ => Ok(Company()));

        var results = Run(Script, http, Values((Key, "C07000001")), apiKey: ConsumerKeyAndSecret);

        Assert.Equal(2, http.Requests.Count);
        var tokenRequest = http.Requests[0];
        Assert.Equal(TokenUrl, tokenRequest.Url);
        Assert.Equal("POST", tokenRequest.Method);
        Assert.Equal("application/x-www-form-urlencoded", tokenRequest.Header("Content-Type"));
        Assert.Equal("grant_type=client_credentials&client_id=consumer-key&client_secret=consumer-secret", (string)tokenRequest.Body);

        var apiRequest = http.Requests[1];
        Assert.Equal(UrlFor("C07000001"), apiRequest.Url);
        Assert.Equal("GET", apiRequest.Method);
        Assert.Equal("Bearer token-1", apiRequest.Header("Authorization"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["cbris.brn"] = "C07000001",
            ["cbris.fileNumber"] = "C07000001",
            ["cbris.name"] = "EXAMPLE TRADING LTD",
            ["cbris.formerName"] = "EXAMPLE LTD",
            ["cbris.status"] = "Live",
            ["cbris.category"] = "Domestic",
            ["cbris.subCategory"] = "Company Limited by Shares",
            ["cbris.type"] = "Private",
            ["cbris.nature"] = "Domestic",
            ["cbris.incorporationDate"] = "2007-01-15",
            ["cbris.address"] = "1 Example Street, Port Louis",
        }, Stringify(result.Data));
        Assert.IsType<string>(result.Data["cbris.incorporationDate"]);
    }

    [Theory]
    [InlineData("2007-01-15", "2007-01-15")]
    [InlineData("2007-01-15T00:00:00", "2007-01-15")]
    [InlineData("15/01/2007", "2007-01-15")]
    [InlineData("15-01-2007", "2007-01-15")]
    [InlineData("Jan 15, 2007", null)]
    public void Dates_AreStoredAsYyyyMmDd(string incorporationDate, string expected)
    {
        var http = Http(_ => Ok(Company().Replace("\"2007-01-15\"", $"\"{incorporationDate}\"")));

        var data = Assert.Single(Run(Script, http, Values((Key, "C07000001")), apiKey: ConsumerKeyAndSecret)).Data;

        if (expected == null)
        {
            Assert.False(data.ContainsKey("cbris.incorporationDate"));
        }
        else
        {
            Assert.Equal(expected, data["cbris.incorporationDate"]);
        }
    }

    [Theory]
    [InlineData("C07000001")]
    [InlineData("c07000001")]
    [InlineData("C07 000 001")]
    [InlineData("C07-000001")]
    public void NormalisesBrn(string brn)
    {
        var http = Http(_ => Ok(Company()));

        Run(Script, http, Values((Key, brn)), apiKey: ConsumerKeyAndSecret);

        Assert.Equal(UrlFor("C07000001"), http.Requests.Single(r => r.Url != TokenUrl).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("C0700000")] // too short
    [InlineData("070000001")] // no letter
    [InlineData("CC7000001")]
    [InlineData("C07000001&searchCriteria=COMPANY_NAME")]
    public void NoValidBrn_ReturnsNoResultWithoutCallingTheApi(string brn)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, brn)), apiKey: ConsumerKeyAndSecret);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("consumer-key-only")]
    [InlineData(":secret")]
    [InlineData("consumer-key:")]
    public void NoCredentials_ReturnsNoResultWithoutCallingTheApi(string apiKey)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, "C07000001")), apiKey: apiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    // Observed from the real token endpoint with an unknown client ID
    [InlineData("Unauthorized", """{ "error_description": "A valid OAuth client could not be found for client_id: x", "error": "invalid_client" }""")]
    [InlineData("BadRequest", """{ "error": "invalid_grant" }""")]
    public void RejectedConsumerKeyAndSecret_FailsTheRecord(string httpStatus, string content)
    {
        var http = new FakeHttp(r => r.Url == TokenUrl ? Respond(httpStatus, content) : Ok(Company()));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "C07000001")), apiKey: ConsumerKeyAndSecret));

        Assert.Contains("rejected the consumer key and secret in the API Key field", ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
        Assert.Single(http.Requests);
    }

    [Theory]
    // Observed from the real gateway with a token it doesn't accept (HTTP 500, WSO2 code 900900)
    [InlineData("InternalServerError", """{ "code": "900900", "message": "Unclassified Authentication Failure", "description": "Access failure for API: /cbris-search-basic, version: 1.0.0 status: (900900) - Unclassified Authentication Failure" }""")]
    // Observed from the real gateway with another invalid token (HTTP 401, WSO2 code 900901)
    [InlineData("Unauthorized", """{ "code": "900901", "message": "Invalid Credentials", "description": "Access failure for API: /cbris-search-basic, version: 1.0.0 status: (900901) - Invalid Credentials. Make sure you have provided the correct security credentials" }""")]
    // WSO2's answer when the application isn't subscribed to the API
    [InlineData("Forbidden", """{ "code": "900908", "message": "Resource forbidden ", "description": "User is NOT authorized to access the Resource. API Subscription validation failed." }""")]
    public void RejectedAccessToken_GetsNewTokenOnceThenFailsTheRecord(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "C07000001")), apiKey: ConsumerKeyAndSecret));

        Assert.Contains("rejected the credentials in the API Key field", ex.Message);
        Assert.Equal(new[] { TokenUrl, UrlFor("C07000001"), TokenUrl, UrlFor("C07000001") }, http.Requests.Select(r => r.Url));
    }

    [Fact]
    public void ExpiredCachedToken_IsReplacedOnce()
    {
        var http = Http(r => r.Header("Authorization") == "Bearer token-1"
            ? Respond("Unauthorized", """{ "code": "900901", "message": "Invalid Credentials" }""")
            : Ok(Company()));

        var result = Assert.Single(Run(Script, http, Values((Key, "C07000001")), apiKey: ConsumerKeyAndSecret));

        Assert.Equal("EXAMPLE TRADING LTD", result.Data["cbris.name"].ToString());
        Assert.Equal("Bearer token-2", http.Requests[3].Header("Authorization"));
    }

    [Fact]
    public void Token_IsReusedForTheNextRecord()
    {
        var http = Http(_ => Ok(Company()));
        var cache = new FakeCache();

        Run(Script, http, Values((Key, "C07000001")), cache, ConsumerKeyAndSecret);
        Run(Script, http, Values((Key, "C08012345")), cache, ConsumerKeyAndSecret);

        Assert.Single(http.Requests, r => r.Url == TokenUrl);
        Assert.All(http.Requests.Where(r => r.Url != TokenUrl), r => Assert.Equal("Bearer token-1", r.Header("Authorization")));
    }

    [Theory]
    [InlineData("OK", """{ "message": "No record found", "organisationBasicInfo": null }""")]
    [InlineData("OK", """{ "message": "SUCCESS", "organisationBasicInfo": { "companyDetails": { "orgName": "" } } }""")]
    [InlineData("NotFound", """{ "message": "Not Found" }""")]
    [InlineData("BadRequest", "")]
    [InlineData("InternalServerError", """{ "message": "Internal Server Error" }""")]
    [InlineData("OK", "not json")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "C07000001")), cache, ConsumerKeyAndSecret));
        Assert.Empty(Run(Script, http, Values((Key, "C07000001")), cache, ConsumerKeyAndSecret));

        Assert.Equal(2, http.Requests.Count(r => r.Url != TokenUrl));
    }

    [Theory]
    [InlineData("TooManyRequests", "")]
    // WSO2 throttling ("Message throttled out"), for example when the call package is used up
    [InlineData("ServiceUnavailable", """{ "code": "900800", "message": "Message throttled out" }""")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "C07000001")), apiKey: ConsumerKeyAndSecret));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameBrnAgain_UsesCachedAnswer()
    {
        var http = Http(_ => Ok(Company()));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "C07000001")), cache, ConsumerKeyAndSecret);
        var second = Run(Script, http, Values((Key, "c07 000 001")), cache, ConsumerKeyAndSecret);

        Assert.Single(http.Requests, r => r.Url != TokenUrl);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [Key], ConsumerKeyAndSecret);

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
