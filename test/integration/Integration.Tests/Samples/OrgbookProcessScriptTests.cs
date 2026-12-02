using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the OrgBook BC (British Columbia) sample Process Script (docs/samples/orgbook-british-columbia)
/// the same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// OrgBook BC API.
/// </summary>
public class OrgbookProcessScriptTests
{
    private const string Key = "organization.bcRegistrationNumber";
    private const string Url = "https://orgbook.gov.bc.ca/api/v4/search/topic?q=BC0578072&inactive=any&latest=true&revoked=false";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.orgbook-process-script.js");

    // A real search result for BC0578072 (lululemon athletica canada inc.), without credential_type
    private const string LululemonTopic = """
        {"id":594679,"source_id":"BC0578072","type":"registration.registries.ca","names":[{"id":840808,"text":"LULULEMON ATHLETICA CANADA INC.","language":null,"type":"entity_name","credential_id":861822},{"id":3242553,"text":"872184155","language":null,"type":"business_number","credential_id":3358408}],"addresses":[],"attributes":[{"id":5858233,"type":"registration_date","format":"datetime","value":"1999-01-12T08:00:00+00:00","credential_id":861822,"credential_type_id":1},{"id":5858235,"type":"entity_name_effective","format":"datetime","value":"2007-09-11T22:44:39+00:00","credential_id":861822,"credential_type_id":1},{"id":5858237,"type":"entity_status","format":"category","value":"ACT","credential_id":861822,"credential_type_id":1},{"id":5858238,"type":"entity_status_effective","format":"datetime","value":"1999-01-12T08:00:00+00:00","credential_id":861822,"credential_type_id":1},{"id":5858239,"type":"entity_type","format":"category","value":"BC","credential_id":861822,"credential_type_id":1},{"id":5858240,"type":"home_jurisdiction","format":"jurisdiction","value":"BC","credential_id":861822,"credential_type_id":1},{"id":5858241,"type":"reason_description","format":"category","value":"Filing:NOALA","credential_id":861822,"credential_type_id":1}],"credential_set":{"id":594690,"latest_credential_id":861822,"topic_id":594679,"first_effective_date":"1999-01-12T00:00:00-08:00","last_effective_date":null},"inactive":false,"revoked":false,"effective_date":"2007-09-11T15:44:39-07:00","revoked_date":null}
        """;

    // A real search result for A0076250 (a historical extraprovincial registration of Shell Canada)
    private const string ShellTopic = """
        {"id":1,"source_id":"A0076250","type":"registration.registries.ca","names":[{"text":"SHELL CANADA LIMITED SHELL CANADA LIMITEE","type":"entity_name"},{"text":"104829254","type":"business_number"}],"addresses":[],"attributes":[{"type":"registration_date","value":"2008-12-30T20:27:41+00:00"},{"type":"entity_name_effective","value":"2008-12-30T20:27:41+00:00"},{"type":"entity_status","value":"HIS"},{"type":"entity_status_effective","value":"2014-12-01T18:54:40+00:00"},{"type":"entity_type","value":"A"},{"type":"registered_jurisdiction","value":"BC"},{"type":"home_jurisdiction","value":"FD"},{"type":"reason_description","value":"Filing:AMALX"}],"inactive":true,"revoked":false}
        """;

    private static string Results(params string[] topics)
        => $$"""{"total":{{topics.Length}},"page_size":10,"page":1,"results":[{{string.Join(",", topics)}}]}""";

    private static string Topic(string sourceId, string name, bool inactive = false, string status = "ACT")
        => $$"""{"source_id":"{{sourceId}}","names":[{"text":"{{name}}","type":"entity_name"}],"attributes":[{"type":"entity_status","value":"{{status}}"}],"inactive":{{(inactive ? "true" : "false")}}}""";

    [Fact]
    public void RegisteredCompany_GetsTopicAndReturnsOrgbookProperties()
    {
        var http = new FakeHttp(_ => Ok(Results(LululemonTopic)));

        var results = Run(Script, http, Values((Key, "BC0578072")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url, request.Url);
        Assert.Equal("GET", request.Method);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["orgbook.registrationNumber"] = "BC0578072",
            ["orgbook.name"] = "LULULEMON ATHLETICA CANADA INC.",
            ["orgbook.businessNumber"] = "872184155",
            ["orgbook.entityType"] = "BC Company",
            ["orgbook.entityTypeCode"] = "BC",
            ["orgbook.status"] = "Active",
            ["orgbook.statusEffectiveDate"] = "1999-01-12",
            ["orgbook.registrationDate"] = "1999-01-12",
            ["orgbook.nameEffectiveDate"] = "2007-09-11",
            ["orgbook.homeJurisdiction"] = "BC",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["orgbook.registrationDate"]);
    }

    [Fact]
    public void HistoricalExtraprovincialCompany_IsReturnedAsHistorical()
    {
        var http = new FakeHttp(_ => Ok(Results(ShellTopic)));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "A0076250")))).Data);

        Assert.Equal("Historical", data["orgbook.status"]);
        Assert.Equal("Extraprovincial Company", data["orgbook.entityType"]);
        Assert.Equal("FD", data["orgbook.homeJurisdiction"]);
        Assert.Equal("BC", data["orgbook.registeredJurisdiction"]);
        Assert.Equal("2014-12-01", data["orgbook.statusEffectiveDate"]);
    }

    [Theory]
    [InlineData("2007-05-22T06:20:26+00:00", "2007-05-21")] // 11:20 pm in Vancouver (summer time)
    [InlineData("1999-01-12T08:00:00+00:00", "1999-01-12")] // midnight in Vancouver (winter)
    [InlineData("1966-09-01T07:00:00+00:00", "1966-09-01")] // midnight in Vancouver (summer time)
    [InlineData("2017-10-02T23:37:20+00:00", "2017-10-02")]
    public void Dates_AreGivenInPacificTime(string value, string expected)
    {
        var http = new FakeHttp(_ => Ok(Results(
            $$"""{"source_id":"BC0578072","names":[],"attributes":[{"type":"registration_date","value":"{{value}}"}]}""")));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "BC0578072")))).Data);

        Assert.Equal(expected, data["orgbook.registrationDate"]);
    }

    [Fact]
    public void UnknownCodesAndMissingValues_KeepTheCodeAndLeaveOutTheRest()
    {
        var http = new FakeHttp(_ => Ok(Results(
            """{"source_id":"BC0578072","names":[{"text":" ","type":"entity_name"}],"attributes":[{"type":"entity_type","value":"ZZ"},{"type":"entity_status","value":"XYZ"}]}""")));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "BC0578072")))).Data);

        Assert.Equal(new Dictionary<string, string>
        {
            ["orgbook.registrationNumber"] = "BC0578072",
            ["orgbook.entityTypeCode"] = "ZZ",
            ["orgbook.status"] = "XYZ",
        }, data);
    }

    [Theory]
    [InlineData("BC0578072", "BC0578072")]
    [InlineData("bc0578072", "BC0578072")]
    [InlineData(" BC 0578072 ", "BC0578072")]
    [InlineData("BC-0578072", "BC0578072")]
    [InlineData("BC578072", "BC0578072")]
    [InlineData("FM1", "FM0000001")]
    [InlineData("a0076250", "A0076250")]
    public void NormalisesRegistrationNumber(string input, string expected)
    {
        var http = new FakeHttp(_ => Ok(Results()));

        Run(Script, http, Values((Key, input)));

        Assert.Equal($"https://orgbook.gov.bc.ca/api/v4/search/topic?q={expected}&inactive=any&latest=true&revoked=false", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0578072")] // no prefix
    [InlineData("BC00000000")] // 8 digits
    [InlineData("BC0000000")]
    [InlineData("ABCD0578072")]
    [InlineData("BC 057 8072 X")]
    [InlineData("872184155")] // a business number, not a registration number
    public void NoValidRegistrationNumber_ReturnsNoResultWithoutCallingTheApi(string input)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, input)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void OnlyTheTopicWithTheRegistrationNumberIsUsed()
    {
        // The search also matches names and other text
        var http = new FakeHttp(_ => Ok(Results(Topic("FM0999999", "BC0578072 HOLDINGS"), LululemonTopic)));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "BC0578072")))).Data);

        Assert.Equal("LULULEMON ATHLETICA CANADA INC.", data["orgbook.name"]);
    }

    [Fact]
    public void CurrentTopicComesBeforeHistoricalOne()
    {
        var http = new FakeHttp(_ => Ok(Results(
            Topic("BC0578072", "OLD NAME LTD.", inactive: true, status: "HIS"),
            Topic("BC0578072", "NEW NAME LTD."))));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "BC0578072")))).Data);

        Assert.Equal("NEW NAME LTD.", data["orgbook.name"]);
    }

    [Theory]
    [InlineData("OK", """{"total":0,"page_size":10,"page":1,"results":[]}""")]
    [InlineData("OK", """{"total":1,"results":[{"source_id":"FM0999999","names":[]}]}""")]
    [InlineData("NotFound", """{"detail":"Not found."}""")]
    [InlineData("BadRequest", """{"detail":"Invalid"}""")]
    [InlineData("InternalServerError", "")]
    [InlineData("ServiceUnavailable", "<html>Service Unavailable</html>")]
    [InlineData("OK", "not json")]
    [InlineData("OK", "{}")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "BC0578072")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "BC0578072")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "BC0578072"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameRegistrationNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Results(LululemonTopic)));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "BC0578072")), cache);
        var second = Run(Script, http, Values((Key, "bc 578072")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [Key]);

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
