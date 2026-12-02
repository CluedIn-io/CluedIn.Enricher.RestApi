using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Pennsylvania Department of State sample Process Script (docs/samples/dos-pennsylvania)
/// the same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// data.pa.gov API.
/// </summary>
public class PennsylvaniaProcessScriptTests
{
    private const string Key = "organization.pennsylvaniaFilingNumber";
    private const string Url = "https://data.pa.gov/resource/xvd7-5r2c.json";

    private const string Columns = "business_name_source_,filing_number,address_line1,address_line2,city,state,zip,typeofbusinessregistration,creationdate,shortcountyname,county_code";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.pennsylvania-process-script.js");

    // The real grouped row for filing number 0000159516 (The Hershey Company)
    private const string HersheyRow = """
        {"business_name_source_":"THE HERSHEY COMPANY","filing_number":"0000159516","address_line1":"600 North Second Street, Suite 401","city":"Harrisburg","state":"PA","zip":"17101","typeofbusinessregistration":"Foreign Business Corporation","creationdate":"1927-11-02T00:00:00.000","shortcountyname":"Dauphin","county_code":"22"}
        """;

    private static string Row(string name, string address, string countyCode = "22")
        => $$"""{"business_name_source_":"{{name}}","filing_number":"0000159516","address_line1":"{{address}}","city":"Harrisburg","state":"PA","zip":"17101","typeofbusinessregistration":"Domestic Business Corporation","creationdate":"1927-11-02T00:00:00.000","shortcountyname":"Dauphin","county_code":"{{countyCode}}"}""";

    [Fact]
    public void ActiveBusiness_GetsGroupedRowAndReturnsPennsylvaniaProperties()
    {
        var http = new FakeHttp(_ => Ok("[" + HersheyRow + "]"));

        var results = Run(Script, http, Values((Key, "0000159516")));

        var request = Assert.Single(http.Requests);
        // Only the business's own columns, grouped, so the officer rows collapse into one
        Assert.Equal($"{Url}?filing_number=0000159516&$select={Columns}&$group={Columns}&$limit=5", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Null(request.Header("X-App-Token"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["pennsylvania.filingNumber"] = "0000159516",
            ["pennsylvania.name"] = "THE HERSHEY COMPANY",
            ["pennsylvania.registrationType"] = "Foreign Business Corporation",
            ["pennsylvania.creationDate"] = "1927-11-02",
            ["pennsylvania.address"] = "600 North Second Street, Suite 401, Harrisburg, PA 17101",
            ["pennsylvania.city"] = "Harrisburg",
            ["pennsylvania.state"] = "PA",
            ["pennsylvania.postalCode"] = "17101",
            ["pennsylvania.county"] = "Dauphin",
            ["pennsylvania.countyCode"] = "22",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["pennsylvania.creationDate"]);
    }

    [Fact]
    public void SingleDigitCountyCode_IsPadded()
    {
        var http = new FakeHttp(_ => Ok("[" + Row("ACME CORPORATION", "1 Main St", "2") + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "159516")))).Data);

        Assert.Equal("02", data["pennsylvania.countyCode"]);
    }

    [Fact]
    public void SeveralRowsWithTheSameName_TheFirstIsUsed()
    {
        var http = new FakeHttp(_ => Ok("[" + Row("ACME CORPORATION", "1 Main St") + "," + Row("ACME CORPORATION", "2 Main St") + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "159516")))).Data);

        Assert.Equal("1 Main St, Harrisburg, PA 17101", data["pennsylvania.address"]);
    }

    [Fact]
    public void RowsUnderDifferentNames_ReturnNoResultAndAreNotCached()
    {
        var http = new FakeHttp(_ => Ok("[" + Row("ACME CORPORATION", "1 Main St") + "," + Row("OTHER CORPORATION", "1 Main St") + "]"));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "159516")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "159516")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void AppToken_IsSentWhenTheApiKeyFieldHasOne()
    {
        var http = new FakeHttp(_ => Ok("[" + HersheyRow + "]"));

        Run(Script, http, Values((Key, "0000159516")), apiKey: "my-app-token");

        Assert.Equal("my-app-token", Assert.Single(http.Requests).Header("X-App-Token"));
    }

    [Fact]
    public void RejectedAppToken_ThrowsErrorThatIsNotRetried()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", """{ "code": "permission_denied", "error": true, "message": "Invalid app_token specified" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "0000159516")), apiKey: "bogus"));

        Assert.Contains("app token", ex.ToString());
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("0000159516")]
    [InlineData("159516")]
    [InlineData(" 159 516 ")]
    [InlineData("0000-159516")]
    public void NormalisesFilingNumber(string filingNumber)
    {
        var http = new FakeHttp(_ => Ok("[" + HersheyRow + "]"));

        Run(Script, http, Values((Key, filingNumber)));

        Assert.StartsWith(Url + "?filing_number=0000159516&", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0000000000")]
    [InlineData("12345678901")] // too long
    [InlineData("PA159516")]
    public void NoValidFilingNumber_ReturnsNoResultWithoutCallingTheApi(string filingNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, filingNumber)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", "[]")] // inactive or unknown business
    [InlineData("OK", """[{"filing_number":"0000159517","business_name_source_":"OTHER"}]""")]
    [InlineData("BadRequest", """{ "message": "Query coordinator error", "errorCode": "query.soql.no-such-column" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("Forbidden", "<html>Forbidden</html>")] // no app token configured: not a key problem
    [InlineData("OK", "not json")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "0000159516")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "0000159516")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "0000159516"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameFilingNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok("[" + HersheyRow + "]"));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "0000159516")), cache);
        var second = Run(Script, http, Values((Key, "159516")), cache);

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
