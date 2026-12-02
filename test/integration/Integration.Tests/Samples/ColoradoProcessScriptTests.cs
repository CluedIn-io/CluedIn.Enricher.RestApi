using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Colorado Secretary of State sample Process Script (docs/samples/sos-colorado) the same
/// way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// data.colorado.gov API.
/// </summary>
public class ColoradoProcessScriptTests
{
    private const string Key = "organization.coloradoEntityId";
    private const string Url = "https://data.colorado.gov/resource/4ykn-tg5h.json";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.colorado-process-script.js");

    // A real row for entity ID 20031315478 (Molson Coors Beverage Company)
    private const string MolsonCoorsRow = """
        {"entityid":"20031315478","entityname":"Molson Coors Beverage Company","principaladdress1":"320 South Canal Street","principaladdress2":"36th Floor","principalcity":"Chicago","principalstate":"IL","principalzipcode":"60606","principalcountry":"US","mailingaddress1":"PO Box 4030","mailingaddress2":"Bc555","mailingcity":"Golden","mailingstate":"CO","mailingzipcode":"80402","mailingcountry":"US","entitystatus":"Good Standing","jurisdictonofformation":"DE","entitytype":"FPC","agentorganizationname":"Incorporating Services, Ltd.","agentprincipaladdress1":"360 Acoma Street","agentprincipaladdress2":"Unit 118","agentprincipalcity":"Denver","agentprincipalstate":"CO","agentprincipalzipcode":"80223","agentprincipalcountry":"US","entityformdate":"2003-10-03T00:00:00.000"}
        """;

    // A real row for entity ID 18861217679: dissolved, registered agent is a person
    private const string DenverUnionRow = """
        {"entityid":"18861217679","entityname":"DENVER UNION CORPROATION, Dissolved January 17, 1983","principaladdress1":"1512 LARIMER STREET #760","principalcity":"DENVER","principalstate":"CO","principalzipcode":"80202","entitystatus":"Voluntarily Dissolved","jurisdictonofformation":"CO","entitytype":"DPC","agentfirstname":"JOHN","agentmiddlename":"F.","agentlastname":"O'DEA","agentprincipaladdress1":"1512 LARIMER STREET #760","agentprincipalcity":"DENVER","agentprincipalstate":"CO","agentprincipalzipcode":"80202","agentprincipalcountry":"US","entityformdate":"1886-03-29T00:00:00.000"}
        """;

    [Fact]
    public void RegisteredEntity_GetsRowAndReturnsColoradoProperties()
    {
        var http = new FakeHttp(_ => Ok("[" + MolsonCoorsRow + "]"));

        var results = Run(Script, http, Values((Key, "20031315478")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "?entityid=20031315478", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Null(request.Header("X-App-Token"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["colorado.entityId"] = "20031315478",
            ["colorado.name"] = "Molson Coors Beverage Company",
            ["colorado.status"] = "Good Standing",
            ["colorado.entityType"] = "FPC",
            ["colorado.entityTypeDescription"] = "Foreign profit corporation",
            ["colorado.jurisdiction"] = "DE",
            ["colorado.formationDate"] = "2003-10-03",
            ["colorado.principalAddress"] = "320 South Canal Street, 36th Floor, Chicago, IL 60606, US",
            ["colorado.principalCity"] = "Chicago",
            ["colorado.principalState"] = "IL",
            ["colorado.principalPostalCode"] = "60606",
            ["colorado.principalCountry"] = "US",
            ["colorado.mailingAddress"] = "PO Box 4030, Bc555, Golden, CO 80402, US",
            ["colorado.registeredAgent"] = "Incorporating Services, Ltd.",
            ["colorado.registeredAgentAddress"] = "360 Acoma Street, Unit 118, Denver, CO 80223, US",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["colorado.formationDate"]);
    }

    [Fact]
    public void DissolvedEntityWithPersonAsAgent_IsStoredWithItsStatus()
    {
        var http = new FakeHttp(_ => Ok("[" + DenverUnionRow + "]"));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "18861217679")))).Data);

        Assert.Equal("Voluntarily Dissolved", data["colorado.status"]);
        Assert.Equal("JOHN F. O'DEA", data["colorado.registeredAgent"]);
        Assert.Equal("Domestic profit corporation", data["colorado.entityTypeDescription"]);
        Assert.Equal("1512 LARIMER STREET #760, DENVER, CO 80202", data["colorado.principalAddress"]);
        Assert.False(data.ContainsKey("colorado.principalCountry"));
        Assert.False(data.ContainsKey("colorado.mailingAddress"));
    }

    [Theory]
    [InlineData("DPC-PBC", "Domestic profit corporation (public benefit)")]
    [InlineData("DLLC", "Domestic limited liability company")]
    [InlineData("XYZ", null)]
    public void EntityTypeCode_IsDescribedWhenKnown(string code, string description)
    {
        var http = new FakeHttp(_ => Ok($$"""[{"entityid":"20031315478","entityname":"ACME","entitytype":"{{code}}"}]"""));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "20031315478")))).Data);

        Assert.Equal(code, data["colorado.entityType"]);
        if (description == null)
        {
            Assert.False(data.ContainsKey("colorado.entityTypeDescription"));
        }
        else
        {
            Assert.Equal(description, data["colorado.entityTypeDescription"]);
        }
    }

    [Fact]
    public void AppToken_IsSentWhenTheApiKeyFieldHasOne()
    {
        var http = new FakeHttp(_ => Ok("[" + MolsonCoorsRow + "]"));

        Run(Script, http, Values((Key, "20031315478")), apiKey: "my-app-token");

        Assert.Equal("my-app-token", Assert.Single(http.Requests).Header("X-App-Token"));
    }

    [Fact]
    public void RejectedAppToken_ThrowsErrorThatIsNotRetried()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", """{ "code": "permission_denied", "error": true, "message": "Invalid app_token specified" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "20031315478")), apiKey: "bogus"));

        Assert.Contains("app token", ex.ToString());
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("20031315478")]
    [InlineData(" 2003 131 5478 ")]
    [InlineData("2003-1315478")]
    [InlineData("020031315478")]
    public void NormalisesEntityId(string entityId)
    {
        var http = new FakeHttp(_ => Ok("[" + MolsonCoorsRow + "]"));

        Run(Script, http, Values((Key, entityId)));

        Assert.Equal(Url + "?entityid=20031315478", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123456789")] // too short
    [InlineData("200313154781")] // too long
    [InlineData("CO20031315478")]
    [InlineData("abc")]
    public void NoValidEntityId_ReturnsNoResultWithoutCallingTheApi(string entityId)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, entityId)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", "[]")]
    [InlineData("OK", """[{"entityid":"20031315479","entityname":"OTHER"}]""")]
    [InlineData("BadRequest", """{ "message": "Query coordinator error: query.soql.no-such-column", "errorCode": "query.soql.no-such-column" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("Forbidden", "<html>Forbidden</html>")] // no app token configured: not a key problem
    [InlineData("OK", "not json")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "20031315478")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "20031315478")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "20031315478"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameEntityIdAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok("[" + MolsonCoorsRow + "]"));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "20031315478")), cache);
        var second = Run(Script, http, Values((Key, "2003-1315478")), cache);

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
