using System.Collections.Generic;
using System.Linq;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Oregon Secretary of State sample Process Script (docs/samples/sos-oregon) the same way
/// the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// data.oregon.gov API.
/// </summary>
public class OregonProcessScriptTests
{
    private const string Key = "organization.oregonRegistryNumber";
    private const string Url = "https://data.oregon.gov/resource/tckn-sxa6.json";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.oregon-process-script.js");

    // The real rows for registry number 8739914 (Nike, Inc.): one per address or associated name
    private const string NikeRows = """
        [{"registry_number":"8739914","business_name":"NIKE, INC.","entity_type":"DOMESTIC BUSINESS CORPORATION","registry_date":"1969-09-08T00:00:00.000","associated_name_type":"PRINCIPAL PLACE OF BUSINESS","address":"ONE BOWERMAN DRIVE","city":"BEAVERTON","state":"OR","zip":"97005","jurisdiction":"OR","business_details":{"url":"http://egov.sos.state.or.us/br/pkg_web_name_srch_inq.do_name_srch?p_name=&p_regist_nbr=8739914&p_srch=PHASE1&p_print=FALSE&p_entity_status=ACTINA"}}
        ,{"registry_number":"8739914","business_name":"NIKE, INC.","entity_type":"DOMESTIC BUSINESS CORPORATION","registry_date":"1969-09-08T00:00:00.000","associated_name_type":"MAILING ADDRESS","address":"ONE BOWERMAN DRIVE","city":"BEAVERTON","state":"OR","zip":"97005","jurisdiction":"OR","business_details":{"url":"http://egov.sos.state.or.us/br/pkg_web_name_srch_inq.do_name_srch?p_name=&p_regist_nbr=8739914&p_srch=PHASE1&p_print=FALSE&p_entity_status=ACTINA"}}
        ,{"registry_number":"8739914","business_name":"NIKE, INC.","entity_type":"DOMESTIC BUSINESS CORPORATION","registry_date":"1969-09-08T00:00:00.000","associated_name_type":"REGISTERED AGENT","entity_of_record_reg_number":"119890796","entity_of_record_name":"UNITED AGENT GROUP INC.","address":"7185 SW SANDBURG ST STE 110","city":"PORTLAND","state":"OR","zip":"97223","jurisdiction":"OR","business_details":{"url":"http://egov.sos.state.or.us/br/pkg_web_name_srch_inq.do_name_srch?p_name=&p_regist_nbr=8739914&p_srch=PHASE1&p_print=FALSE&p_entity_status=ACTINA"}}]
        """;

    private static string Row(string type, string extra = "")
        => $$"""{"registry_number":"226205391","business_name":"THE SPOT TAVERN","entity_type":"ASSUMED BUSINESS NAME","registry_date":"2024-05-06T14:31:14.000","associated_name_type":"{{type}}","address":"601 SAINT JAMES PL","city":"MOLALLA","state":"OR","zip":"97038","jurisdiction":"OR"{{extra}}}""";

    [Fact]
    public void ActiveBusiness_MergesRowsAndReturnsOregonProperties()
    {
        var http = new FakeHttp(_ => Ok(NikeRows));

        var results = Run(Script, http, Values((Key, "8739914")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "?registry_number=8739914&$order=:id&$limit=50", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Null(request.Header("X-App-Token"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["oregon.registryNumber"] = "8739914",
            ["oregon.name"] = "NIKE, INC.",
            ["oregon.entityType"] = "DOMESTIC BUSINESS CORPORATION",
            ["oregon.registryDate"] = "1969-09-08",
            ["oregon.jurisdiction"] = "OR",
            ["oregon.principalAddress"] = "ONE BOWERMAN DRIVE, BEAVERTON, OR 97005",
            ["oregon.principalCity"] = "BEAVERTON",
            ["oregon.principalState"] = "OR",
            ["oregon.principalPostalCode"] = "97005",
            ["oregon.mailingAddress"] = "ONE BOWERMAN DRIVE, BEAVERTON, OR 97005",
            ["oregon.registeredAgent"] = "UNITED AGENT GROUP INC.",
            ["oregon.registeredAgentAddress"] = "7185 SW SANDBURG ST STE 110, PORTLAND, OR 97223",
            ["oregon.detailsUrl"] = "http://egov.sos.state.or.us/br/pkg_web_name_srch_inq.do_name_srch?p_name=&p_regist_nbr=8739914&p_srch=PHASE1&p_print=FALSE&p_entity_status=ACTINA",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["oregon.registryDate"]);
    }

    [Fact]
    public void SeveralRowsOfTheSameKind_TheFirstIsUsed()
    {
        // Assumed business name with the same authorized representative listed under several spellings
        var http = new FakeHttp(_ => Ok("[" + string.Join(",",
            Row("AUTHORIZED REPRESENTATIVE", ""","entity_of_record_name":"KKR CC, LLC" """),
            Row("PRINCIPAL PLACE OF BUSINESS"),
            Row("AUTHORIZED REPRESENTATIVE", ""","entity_of_record_name":"K KRCC, LLC" """)) + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "226205391")))).Data);

        Assert.Equal("KKR CC, LLC", data["oregon.authorizedRepresentative"]);
        Assert.Equal("ASSUMED BUSINESS NAME", data["oregon.entityType"]);
        Assert.Equal("2024-05-06", data["oregon.registryDate"]);
        Assert.Equal("601 SAINT JAMES PL, MOLALLA, OR 97038", data["oregon.principalAddress"]);
        Assert.False(data.ContainsKey("oregon.registeredAgent"));
        Assert.False(data.ContainsKey("oregon.mailingAddress"));
    }

    [Theory]
    [InlineData(""","first_name":"CHRISTA","last_name":"PALMER" """, "CHRISTA PALMER")]
    [InlineData(""","not_of_record_entity":"ALVA EDWARDS TRUST" """, "ALVA EDWARDS TRUST")]
    [InlineData(""","entity_of_record_name":"UNITED AGENT GROUP INC.","first_name":"X" """, "UNITED AGENT GROUP INC.")]
    public void RegisteredAgentName_IsAnOrganizationOrAPerson(string fields, string expected)
    {
        var http = new FakeHttp(_ => Ok("[" + Row("REGISTERED AGENT", fields) + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "226205391")))).Data);

        Assert.Equal(expected, data["oregon.registeredAgent"]);
    }

    [Fact]
    public void ManyRows_StayWithinTheStatementLimit()
    {
        var rows = Enumerable.Range(0, 50).Select(i => Row(i == 49 ? "MAILING ADDRESS" : "AUTHORIZED REPRESENTATIVE", ""","entity_of_record_name":"REP" """));
        var http = new FakeHttp(_ => Ok("[" + string.Join(",", rows) + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "226205391")))).Data);

        Assert.Equal("601 SAINT JAMES PL, MOLALLA, OR 97038", data["oregon.mailingAddress"]);
    }

    [Fact]
    public void AppToken_IsSentWhenTheApiKeyFieldHasOne()
    {
        var http = new FakeHttp(_ => Ok(NikeRows));

        Run(Script, http, Values((Key, "8739914")), apiKey: "my-app-token");

        Assert.Equal("my-app-token", Assert.Single(http.Requests).Header("X-App-Token"));
    }

    [Fact]
    public void RejectedAppToken_ThrowsErrorThatIsNotRetried()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", """{ "code": "permission_denied", "error": true, "message": "Invalid app_token specified" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "8739914")), apiKey: "bogus"));

        Assert.Contains("app token", ex.ToString());
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("8739914")]
    [InlineData("873991-4")]
    [InlineData(" 873 9914 ")]
    [InlineData("08739914")]
    public void NormalisesRegistryNumber(string registryNumber)
    {
        var http = new FakeHttp(_ => Ok(NikeRows));

        Run(Script, http, Values((Key, registryNumber)));

        Assert.StartsWith(Url + "?registry_number=8739914&", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234")] // too short
    [InlineData("1234567890")] // too long
    [InlineData("OR8739914")]
    public void NoValidRegistryNumber_ReturnsNoResultWithoutCallingTheApi(string registryNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, registryNumber)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", "[]")] // inactive or unknown business
    [InlineData("OK", """[{"registry_number":"8739915","business_name":"OTHER"}]""")]
    [InlineData("BadRequest", """{ "message": "Query coordinator error", "errorCode": "query.soql.no-such-column" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("Forbidden", "<html>Forbidden</html>")] // no app token configured: not a key problem
    [InlineData("OK", "not json")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "8739914")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "8739914")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "8739914"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameRegistryNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(NikeRows));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "8739914")), cache);
        var second = Run(Script, http, Values((Key, "873991-4")), cache);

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
