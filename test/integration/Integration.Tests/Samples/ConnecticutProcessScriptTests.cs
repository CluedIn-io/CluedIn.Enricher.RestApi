using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Connecticut Secretary of the State sample Process Script (docs/samples/sots-connecticut)
/// the same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// data.ct.gov API.
/// </summary>
public class ConnecticutProcessScriptTests
{
    private const string Key = "organization.connecticutBusinessId";
    private const string Url = "https://data.ct.gov/resource/n7gp-d28j.json";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.connecticut-process-script.js");

    // A real row for business ID 0668349 (Aetna Inc.)
    private const string AetnaRow = """
        {"id":"001t000000WmspmAAB","name":"AETNA INC.","business_type":"Stock","status":"Active","sub_status":"Annual report due","accountnumber":"0668349","annual_report_due_date":"2027-12-13T00:00:00.000","began_transacting_in_ct":"2000-12-13T00:00:00.000","billingstreet":"151 Farmington Avenue","billingcity":"Hartford","billingcountry":"United States","billingpostalcode":"06156","billingstate":"CT","business_email_address":"CLS-CTARMSEVIDENCE@WOLTERSKLUWER.COM","business_name_in_state_country":"AETNA INC.","citizenship":"Foreign","country_formation":"United States","date_registration":"2000-12-13T00:00:00.000","formation_place":"PA","state_or_territory_formation":"PA","mailing_address":"151 Farmington Avenue , ,Hartford ,CT ,United States ,06156","woman_owned_organization":false,"veteran_owned_organization":false,"minority_owned_organization":false,"org_owned_by_person_s_with":false,"organization_is_lgbtqi_owned":false,"naics_code":"Offices of Other Holding Companies (551112)","naics_sub_code":"551112","create_dt":"2026-12-01 00:15:45.2400000"}
        """;

    // A real row for business ID 0012359: administratively dissolved, business street "NONE"
    private const string DissolvedRow = """
        {"id":"001t000000WmSVHAA3","name":"DADDY'S DELICATESSEN OF STAMFORD, INC.","business_type":"Stock","status":"Dissolved","sub_status":"No Agent","accountnumber":"0012359","annual_report_due_date":"2012-09-27T00:00:00.000","billingstreet":"NONE","citizenship":"Domestic","date_registration":"1975-09-29T00:00:00.000","formation_place":"CT","state_or_territory_formation":"Connecticut","date_of_organization_meeting":"1975-09-05T00:00:00.000","dissolution_date":"2021-11-15T00:00:00.000","mailing_address":"96 BOXWOOD DRIVE , ,STAMFORD ,CT , ,06906","woman_owned_organization":false,"veteran_owned_organization":false,"minority_owned_organization":false,"org_owned_by_person_s_with":false,"organization_is_lgbtqi_owned":false,"reason_for_administrative":"Failure to appoint or maintain an agent for service","total_authorized_shares":"200","create_dt":"2026-12-01 00:14:42.0266667"}
        """;

    [Fact]
    public void RegisteredBusiness_GetsRowAndReturnsConnecticutProperties()
    {
        var http = new FakeHttp(_ => Ok("[" + AetnaRow + "]"));

        var results = Run(Script, http, Values((Key, "0668349")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "?accountnumber=0668349", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Null(request.Header("X-App-Token"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["connecticut.businessId"] = "0668349",
            ["connecticut.recordId"] = "001t000000WmspmAAB",
            ["connecticut.name"] = "AETNA INC.",
            ["connecticut.businessType"] = "Stock",
            ["connecticut.status"] = "Active",
            ["connecticut.subStatus"] = "Annual report due",
            ["connecticut.citizenship"] = "Foreign",
            ["connecticut.formationPlace"] = "PA",
            ["connecticut.formationCountry"] = "United States",
            ["connecticut.nameInFormationJurisdiction"] = "AETNA INC.",
            ["connecticut.registrationDate"] = "2000-12-13",
            ["connecticut.beganTransactingDate"] = "2000-12-13",
            ["connecticut.annualReportDueDate"] = "2027-12-13",
            ["connecticut.address"] = "151 Farmington Avenue, Hartford, CT 06156, United States",
            ["connecticut.city"] = "Hartford",
            ["connecticut.state"] = "CT",
            ["connecticut.postalCode"] = "06156",
            ["connecticut.country"] = "United States",
            ["connecticut.mailingAddress"] = "151 Farmington Avenue, Hartford, CT, United States, 06156",
            ["connecticut.email"] = "CLS-CTARMSEVIDENCE@WOLTERSKLUWER.COM",
            ["connecticut.naicsCode"] = "551112",
            ["connecticut.naicsDescription"] = "Offices of Other Holding Companies",
            ["connecticut.updatedDate"] = "2026-12-01",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["connecticut.registrationDate"]);
    }

    [Fact]
    public void DissolvedBusiness_IsStoredWithDissolutionDetailsAndWithoutPlaceholderAddress()
    {
        var http = new FakeHttp(_ => Ok("[" + DissolvedRow + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "12359")))).Data);

        Assert.Equal("Dissolved", data["connecticut.status"]);
        Assert.Equal("2021-11-15", data["connecticut.dissolutionDate"]);
        Assert.Equal("Failure to appoint or maintain an agent for service", data["connecticut.dissolutionReason"]);
        Assert.Equal("Connecticut", data["connecticut.formationPlace"]);
        Assert.Equal("200", data["connecticut.totalAuthorizedShares"]);
        Assert.Equal("96 BOXWOOD DRIVE, STAMFORD, CT, 06906", data["connecticut.mailingAddress"]);
        Assert.False(data.ContainsKey("connecticut.address")); // billingstreet is "NONE"
    }

    [Fact]
    public void NaicsCodeWithoutSubCode_IsReadFromTheDescription()
    {
        var http = new FakeHttp(_ => Ok("""[{"accountnumber":"0668349","name":"ACME LLC","naics_code":"Temporary Help Services (561320)","billing_unit":"`","mailing_address":", , , , ,"}]"""));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "0668349")))).Data);

        Assert.Equal("561320", data["connecticut.naicsCode"]);
        Assert.Equal("Temporary Help Services", data["connecticut.naicsDescription"]);
        Assert.False(data.ContainsKey("connecticut.mailingAddress"));
        Assert.False(data.ContainsKey("connecticut.address"));
    }

    [Fact]
    public void AppToken_IsSentWhenTheApiKeyFieldHasOne()
    {
        var http = new FakeHttp(_ => Ok("[" + AetnaRow + "]"));

        Run(Script, http, Values((Key, "0668349")), apiKey: "my-app-token");

        Assert.Equal("my-app-token", Assert.Single(http.Requests).Header("X-App-Token"));
    }

    [Fact]
    public void RejectedAppToken_ThrowsErrorThatIsNotRetried()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", """{ "code": "permission_denied", "error": true, "message": "Invalid app_token specified" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "0668349")), apiKey: "bogus"));

        Assert.Contains("app token", ex.ToString());
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("0668349")]
    [InlineData("668349")]
    [InlineData(" 066-8349 ")]
    public void NormalisesBusinessId(string businessId)
    {
        var http = new FakeHttp(_ => Ok("[" + AetnaRow + "]"));

        Run(Script, http, Values((Key, businessId)));

        Assert.Equal(Url + "?accountnumber=0668349", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0000000")]
    [InlineData("12345678")] // too long
    [InlineData("CT0668349")]
    public void NoValidBusinessId_ReturnsNoResultWithoutCallingTheApi(string businessId)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, businessId)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", "[]")]
    [InlineData("OK", """[{"accountnumber":"0668348","name":"OTHER"}]""")]
    [InlineData("BadRequest", """{ "message": "Query coordinator error", "errorCode": "query.soql.no-such-column" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("Forbidden", "<html>Forbidden</html>")] // no app token configured: not a key problem
    [InlineData("OK", "not json")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "0668349")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "0668349")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "0668349"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameBusinessIdAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok("[" + AetnaRow + "]"));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "0668349")), cache);
        var second = Run(Script, http, Values((Key, "668349")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [Key], apiKey: "my-app-token");

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
