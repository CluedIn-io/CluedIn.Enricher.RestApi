using System;
using System.Collections.Generic;
using Jint.Runtime;
using Newtonsoft.Json.Linq;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the ASIC company dataset sample Process Script (docs/samples/asic-australia) the same way
/// the V2 REST API enricher does, against a fake <c>http</c> object instead of data.gov.au.
/// </summary>
public class AsicProcessScriptTests
{
    private const string Key = "organization.acn";
    private const string Url = "https://data.gov.au/data/api/3/action/datastore_search";
    private const string ResourceId = "5c3914e6-413e-4a2c-b890-bf8efe3eabf2";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.asic-process-script.js");

    // A real response for 004028077 (BHP Group Limited): one row for each name the company has had
    private const string Bhp = """
        {
          "success": true,
          "result": {
            "filters": { "ACN": "004028077" },
            "resource_id": "5c3914e6-413e-4a2c-b890-bf8efe3eabf2",
            "records": [
              { "_id": 104641, "Company Name": "BHP BILLITON LIMITED", "ACN": "004028077", "Type": "APUB", "Class": "LMSH", "Sub Class": "LIST", "Status": "REGD",
                "Date of Registration": "13/08/1885", "Date of Deregistration": null, "Previous State of Registration": "VIC", "State Registration number": "C0000948S",
                "Modified since last report": null, "Current Name Indicator": null, "ABN": "49004028077", "Current Name": "BHP GROUP LIMITED", "Current Name Start Date": "19/11/2018" },
              { "_id": 104642, "Company Name": "BHP GROUP LIMITED", "ACN": "004028077", "Type": "APUB", "Class": "LMSH", "Sub Class": "LIST", "Status": "REGD",
                "Date of Registration": "13/08/1885", "Date of Deregistration": null, "Previous State of Registration": "VIC", "State Registration number": "C0000948S",
                "Modified since last report": null, "Current Name Indicator": "Y", "ABN": "49004028077", "Current Name": null, "Current Name Start Date": null },
              { "_id": 104643, "Company Name": "BHP LIMITED", "ACN": "004028077", "Type": "APUB", "Class": "LMSH", "Sub Class": "LIST", "Status": "REGD",
                "Date of Registration": "13/08/1885", "Date of Deregistration": null, "Previous State of Registration": "VIC", "State Registration number": "C0000948S",
                "Modified since last report": null, "Current Name Indicator": null, "ABN": "49004028077", "Current Name": "BHP GROUP LIMITED", "Current Name Start Date": "19/11/2018" },
              { "_id": 104644, "Company Name": "THE BROKEN HILL PROPRIETARY COMPANY LIMITED", "ACN": "004028077", "Type": "APUB", "Class": "LMSH", "Sub Class": "LIST", "Status": "REGD",
                "Date of Registration": "13/08/1885", "Date of Deregistration": null, "Previous State of Registration": "VIC", "State Registration number": "C0000948S",
                "Modified since last report": null, "Current Name Indicator": null, "ABN": "49004028077", "Current Name": "BHP GROUP LIMITED", "Current Name Start Date": "19/11/2018" }
            ],
            "total": 4
          }
        }
        """;

    // A real response for 000000260, a deregistered company without an ABN (the dataset writes 0)
    private const string Deregistered = """
        {
          "success": true,
          "result": {
            "records": [
              { "_id": 12, "Company Name": "COMMONWEALTH PORTLAND CEMENT COMPANY PTY LTD", "ACN": "000000260", "Type": "APTY", "Class": "LMSH", "Sub Class": "PROP", "Status": "DRGD",
                "Date of Registration": "27/05/1907", "Date of Deregistration": "13/03/2026", "Previous State of Registration": "NSW", "State Registration number": "00010535",
                "Modified since last report": null, "Current Name Indicator": "Y", "ABN": "0", "Current Name": null, "Current Name Start Date": null }
            ],
            "total": 1
          }
        }
        """;

    [Fact]
    public void RegisteredCompany_QueriesByExactAcnAndReturnsCurrentNameRow()
    {
        var http = new FakeHttp(_ => Ok(Bhp));

        var results = Run(Script, http, Values((Key, "004028077")));

        var request = Assert.Single(http.Requests);
        Assert.Equal("GET", request.Method);
        var uri = new Uri(request.Url);
        Assert.Equal(Url, uri.GetLeftPart(UriPartial.Path));
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        Assert.Equal(ResourceId, query["resource_id"]);
        Assert.Equal("004028077", (string)JObject.Parse(query["filters"])["ACN"]);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["asic.acn"] = "004028077",
            ["asic.name"] = "BHP GROUP LIMITED",
            ["asic.formerNames"] = "BHP BILLITON LIMITED; BHP LIMITED; THE BROKEN HILL PROPRIETARY COMPANY LIMITED",
            ["asic.currentNameStartDate"] = "2018-11-19",
            ["asic.abn"] = "49004028077",
            ["asic.type"] = "Australian public company",
            ["asic.typeCode"] = "APUB",
            ["asic.class"] = "Limited by shares",
            ["asic.classCode"] = "LMSH",
            ["asic.subClass"] = "Listed public company",
            ["asic.subClassCode"] = "LIST",
            ["asic.status"] = "Registered",
            ["asic.statusCode"] = "REGD",
            ["asic.registrationDate"] = "1885-08-13",
            ["asic.previousState"] = "VIC",
            ["asic.stateRegistrationNumber"] = "C0000948S",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["asic.registrationDate"]);
    }

    [Fact]
    public void DeregisteredCompany_StoresStatusAndDateAndLeavesOutAbnZero()
    {
        var http = new FakeHttp(_ => Ok(Deregistered));

        var result = Assert.Single(Run(Script, http, Values((Key, "000000260"))));

        Assert.Equal("Deregistered", result.Data["asic.status"].ToString());
        Assert.Equal("DRGD", result.Data["asic.statusCode"].ToString());
        Assert.Equal("2026-03-13", result.Data["asic.deregistrationDate"].ToString());
        Assert.False(result.Data.ContainsKey("asic.abn"));
        Assert.False(result.Data.ContainsKey("asic.formerNames"));
        Assert.False(result.Data.ContainsKey("asic.currentNameStartDate"));
    }

    [Fact]
    public void NoCurrentNameRow_UsesTheCurrentNameOfAHistoricRow()
    {
        var http = new FakeHttp(_ => Ok(Bhp.Replace("\"Current Name Indicator\": \"Y\"", "\"Current Name Indicator\": null")));

        var result = Assert.Single(Run(Script, http, Values((Key, "004028077"))));

        Assert.Equal("BHP GROUP LIMITED", result.Data["asic.name"].ToString());
        Assert.Equal("BHP BILLITON LIMITED; BHP LIMITED; THE BROKEN HILL PROPRIETARY COMPANY LIMITED", result.Data["asic.formerNames"].ToString());
    }

    [Fact]
    public void UnknownCodes_StoreOnlyTheCode()
    {
        var http = new FakeHttp(_ => Ok(Deregistered.Replace("\"DRGD\"", "\"XXXX\"")));

        var result = Assert.Single(Run(Script, http, Values((Key, "000000260"))));

        Assert.Equal("XXXX", result.Data["asic.statusCode"].ToString());
        Assert.False(result.Data.ContainsKey("asic.status"));
    }

    [Theory]
    [InlineData("004028077")]
    [InlineData("004 028 077")]
    [InlineData("004-028-077")]
    [InlineData("ACN 004 028 077")]
    [InlineData("a.c.n. 004028077")]
    [InlineData("4028077")] // lost its leading zeros
    public void NormalisesAcn(string acn)
    {
        var http = new FakeHttp(_ => Ok(Bhp));

        Assert.Single(Run(Script, http, Values((Key, acn))));

        var query = System.Web.HttpUtility.ParseQueryString(new Uri(Assert.Single(http.Requests).Url).Query);
        Assert.Equal("004028077", (string)JObject.Parse(query["filters"])["ACN"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("004028078")] // wrong check digit
    [InlineData("123123125")] // wrong check digit
    [InlineData("12345")]
    [InlineData("1004028077")] // 10 digits
    [InlineData("49004028077")] // an ABN, not an ACN
    [InlineData("ABC004028077")]
    public void NoValidAcn_ReturnsNoResultWithoutCallingTheApi(string acn)
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Empty(Run(Script, http, Values((Key, acn))));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", """{ "success": true, "result": { "records": [], "total": 0 } }""")]
    [InlineData("OK", """{ "success": true, "result": { "records": [{ "ACN": "123123124", "Company Name": "OTHER" }] } }""")]
    [InlineData("Conflict", """{ "success": false, "error": { "__type": "Validation Error" } }""")]
    [InlineData("NotFound", "<!DOCTYPE html><html></html>")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", "not json")]
    public void ApiHasNoAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "004028077")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "004028077")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("TooManyRequests")]
    [InlineData("ServiceUnavailable")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "004028077"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameAcnAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Bhp));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "004028077")), cache);
        var second = Run(Script, http, Values((Key, "ACN 004 028 077")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Equal("[]", TestConnection(Script, http, [Key]));
        Assert.Empty(http.Requests);
    }
}
