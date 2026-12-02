using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the New York Department of State sample Process Script (docs/samples/dos-new-york) the same
/// way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// data.ny.gov API.
/// </summary>
public class NewYorkProcessScriptTests
{
    private const string Key = "organization.newYorkDosId";
    private const string Url = "https://data.ny.gov/resource/n9v6-gdp6.json";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.newyork-process-script.js");

    // A real row for DOS ID 30059 (International Business Machines Corporation)
    private const string IbmRow = """
        {"dos_id":"30059","current_entity_name":"INTERNATIONAL BUSINESS MACHINES CORPORATION","initial_dos_filing_date":"1911-06-16T00:00:00.000","county":"Westchester","jurisdiction":"New York","entity_type":"DOMESTIC BUSINESS CORPORATION","dos_process_name":"C/O CORPORATION SERVICE COMPANY","dos_process_address_1":"80 STATE STREET","dos_process_city":"ALBANY","dos_process_state":"NY","dos_process_zip":"122072543","chairman_name":"ARVIND KRISHNA","chairman_address_1":"ARVIND KRISHNA","chairman_city":"ARMONK","chairman_state":"NY","chairman_zip":"10504"}
        """;

    // A real row for DOS ID 4154481, with a registered agent and a location
    private const string ServicesCorpRow = """
        {"dos_id":"4154481","current_entity_name":"011 SERVICES CORP.","initial_dos_filing_date":"2011-10-18T00:00:00.000","county":"New York","jurisdiction":"New York","entity_type":"DOMESTIC BUSINESS CORPORATION","dos_process_name":"011 SERVICES CORP.","dos_process_address_1":"61-20 185TH ST","dos_process_address_2":"#2","dos_process_city":"FRESH MEADOWS","dos_process_state":"NY","dos_process_zip":"11365","chairman_name":"ALLAN CHEMTOB","chairman_address_1":"ALLAN CHEMTOB","chairman_address_2":"#2","chairman_city":"FRESH MEADOWS","chairman_state":"NY","chairman_zip":"11365","registered_agent_name":"SPIEGEL & UTRERA, P.A., P.C.","registered_agent_address_1":"1 MAIDEN LANE 5TH FLOOR","registered_agent_city":"NEW YORK","registered_agent_state":"NEW YORK","registered_agent_zip":"10038","location_name":"011 SERVICES CORP.","location_address_1":"61-20 185TH ST","location_address_2":"#2","location_city":"FRESH MEADOWS","location_state":"NY","location_zip":"11365"}
        """;

    [Fact]
    public void ActiveEntity_GetsRowAndReturnsNewYorkProperties()
    {
        var http = new FakeHttp(_ => Ok("[" + IbmRow + "]"));

        var results = Run(Script, http, Values((Key, "30059")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "?dos_id=30059", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Null(request.Header("X-App-Token"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["newyork.dosId"] = "30059",
            ["newyork.name"] = "INTERNATIONAL BUSINESS MACHINES CORPORATION",
            ["newyork.entityType"] = "DOMESTIC BUSINESS CORPORATION",
            ["newyork.jurisdiction"] = "New York",
            ["newyork.county"] = "Westchester",
            ["newyork.initialFilingDate"] = "1911-06-16",
            ["newyork.processName"] = "C/O CORPORATION SERVICE COMPANY",
            ["newyork.processAddress"] = "80 STATE STREET, ALBANY, NY 12207-2543",
            ["newyork.ceoName"] = "ARVIND KRISHNA",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["newyork.initialFilingDate"]);
    }

    [Fact]
    public void RegisteredAgentAndLocation_AreAddedWhenPresent()
    {
        var http = new FakeHttp(_ => Ok("[" + ServicesCorpRow + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "4154481")))).Data);

        Assert.Equal("SPIEGEL & UTRERA, P.A., P.C.", data["newyork.registeredAgent"]);
        Assert.Equal("1 MAIDEN LANE 5TH FLOOR, NEW YORK, NEW YORK 10038", data["newyork.registeredAgentAddress"]);
        Assert.Equal("011 SERVICES CORP.", data["newyork.locationName"]);
        Assert.Equal("61-20 185TH ST, #2, FRESH MEADOWS, NY 11365", data["newyork.locationAddress"]);
        Assert.Equal("61-20 185TH ST, #2, FRESH MEADOWS, NY 11365", data["newyork.processAddress"]);
    }

    [Fact]
    public void AppToken_IsSentWhenTheApiKeyFieldHasOne()
    {
        var http = new FakeHttp(_ => Ok("[" + IbmRow + "]"));

        Run(Script, http, Values((Key, "30059")), apiKey: "my-app-token");

        Assert.Equal("my-app-token", Assert.Single(http.Requests).Header("X-App-Token"));
    }

    [Fact]
    public void RejectedAppToken_ThrowsErrorThatIsNotRetried()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", """{ "code": "permission_denied", "error": true, "message": "Invalid app_token specified" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "30059")), apiKey: "bogus"));

        Assert.Contains("app token", ex.ToString());
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("30059")]
    [InlineData("0030059")]
    [InlineData(" 30 059 ")]
    [InlineData("30-059")]
    public void NormalisesDosId(string dosId)
    {
        var http = new FakeHttp(_ => Ok("[" + IbmRow + "]"));

        Run(Script, http, Values((Key, dosId)));

        Assert.Equal(Url + "?dos_id=30059", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("123456789")] // too long
    [InlineData("DOS30059")]
    public void NoValidDosId_ReturnsNoResultWithoutCallingTheApi(string dosId)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, dosId)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", "[]")] // inactive or unknown entity
    [InlineData("OK", """[{"dos_id":"30058","current_entity_name":"OTHER"}]""")]
    [InlineData("BadRequest", """{ "message": "Query coordinator error", "errorCode": "query.soql.no-such-column" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("Forbidden", "<html>Forbidden</html>")] // no app token configured: not a key problem
    [InlineData("OK", "not json")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "30059")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "30059")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "30059"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameDosIdAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok("[" + IbmRow + "]"));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "30059")), cache);
        var second = Run(Script, http, Values((Key, "0030059")), cache);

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
