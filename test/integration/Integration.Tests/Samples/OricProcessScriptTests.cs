using System;
using System.Collections.Generic;
using System.Linq;
using Jint.Runtime;
using Newtonsoft.Json.Linq;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the ORIC Indigenous corporations sample Process Script (docs/samples/oric-australia) the
/// same way the V2 REST API enricher does, against a fake <c>http</c> object instead of data.gov.au.
/// </summary>
public class OricProcessScriptTests
{
    private const string Key = "organization.icn";
    private const string PackageShowUrl = "https://data.gov.au/data/api/3/action/package_show?id=aboriginal-and-torres-strait-islander-corporations-oric";
    private const string SearchUrl = "https://data.gov.au/data/api/3/action/datastore_search";
    private const string NewestResourceId = "6b892e8b-0e92-49d7-8178-7e5fd8faf546";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.oric-process-script.js");

    // A shortened real package_show response: the resources are not in date order, and older
    // ones may not be searchable (datastore_active false)
    private const string Dataset = """
        {
          "success": true,
          "result": {
            "name": "aboriginal-and-torres-strait-islander-corporations-oric",
            "resources": [
              { "id": "b68d4b36-92f5-4d35-bf20-556e618263a1", "name": "13 October 2026 dataset", "datastore_active": true, "created": "2026-10-14T00:58:40.386816" },
              { "id": "6b892e8b-0e92-49d7-8178-7e5fd8faf546", "name": "8 November 2026 dataset", "datastore_active": true, "created": "2026-11-08T22:30:10.675559" },
              { "id": "ac1e7c6e-413d-438a-879a-bfe6280c110a", "name": "27 March 2025 dataset", "datastore_active": false, "created": "2025-03-27T23:36:12.876706" },
              { "id": "00000000-0000-0000-0000-000000000000", "name": "Not searchable", "datastore_active": false, "created": "2026-12-01T00:00:00" }
            ]
          }
        }
        """;

    // A real datastore_search response for ICN 2
    private const string Urapuntja = """
        {
          "success": true,
          "result": {
            "filters": { "ICN": "2" },
            "records": [{
              "_id": 1, "ICN": "2", "Corporation Name": "Urapuntja Health Service Aboriginal Corporation", "Status Reason": "Registered",
              "Registered On": "1/02/1979", "Deregistered On": null, "Corporation Size": "Large", "ABN": "45449518275",
              "State/Territory (Main place of business) (Address)": "NT", "Postcode (Main place of business) (Address)": "0871",
              "Industry Sector(s)": "Health care and health promotion > Medical clinic or services, Health care and health promotion, Health care and health promotion > Community and social wellbeing",
              "Corporation registered with ACNC?": "Yes",
              "2023 Total Income": ">=$5m", "2023 Total Assets": "<$100k", "2023 Number of Employees": ">24",
              "2024 Total Income": ">=$5m", "2024 Total Assets": "<$100k", "2024 Number of Employees": ">24",
              "2025 Total Income": ">=$5m", "2025 Total Assets": ">=$2.5m", "2025 Number of Employees": ">24",
              "URL": "https://mycorp.oric.gov.au/public-register/public-register-details/?id=da6025c6-b605-f011-bae2-6045bde55d79"
            }],
            "total": 1
          }
        }
        """;

    // A real datastore_search response for ICN 3124, a deregistered corporation
    private const string Deregistered = """
        {
          "success": true,
          "result": {
            "records": [{
              "_id": 2920, "ICN": "3124", "Corporation Name": "Ngwaui Jowan Aboriginal Corporation", "Status Reason": "Deregistered",
              "Registered On": "2/02/1998", "Deregistered On": "2/06/2004", "Corporation Size": null, "ABN": null,
              "State/Territory (Main place of business) (Address)": null, "Postcode (Main place of business) (Address)": null,
              "Industry Sector(s)": null, "Corporation registered with ACNC?": "No",
              "2023 Total Income": null, "2023 Total Assets": null, "2023 Number of Employees": null,
              "2024 Total Income": null, "2024 Total Assets": null, "2024 Number of Employees": null,
              "2025 Total Income": null, "2025 Total Assets": null, "2025 Number of Employees": null,
              "URL": "https://mycorp.oric.gov.au/public-register/public-register-details/?id=c2deb4cb-b605-f011-bae2-7c1e522a8ae7"
            }],
            "total": 1
          }
        }
        """;

    private static FakeHttp Api(string search, string dataset = Dataset)
        => new(request => request.Url.StartsWith(PackageShowUrl, StringComparison.Ordinal) ? Ok(dataset) : Ok(search));

    private static JObject Filters(SentRequest request)
        => JObject.Parse(System.Web.HttpUtility.ParseQueryString(new Uri(request.Url).Query)["filters"]);

    [Fact]
    public void RegisteredCorporation_FindsNewestResourceThenReturnsOricProperties()
    {
        var http = Api(Urapuntja);

        var results = Run(Script, http, Values((Key, "2")));

        Assert.Equal(2, http.Requests.Count);
        Assert.Equal(PackageShowUrl, http.Requests[0].Url);
        var search = new Uri(http.Requests[1].Url);
        Assert.Equal(SearchUrl, search.GetLeftPart(UriPartial.Path));
        Assert.Equal(NewestResourceId, System.Web.HttpUtility.ParseQueryString(search.Query)["resource_id"]);
        Assert.Equal("2", (string)Filters(http.Requests[1])["ICN"]);
        Assert.All(http.Requests, x => Assert.Equal("GET", x.Method));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["oric.icn"] = "2",
            ["oric.name"] = "Urapuntja Health Service Aboriginal Corporation",
            ["oric.status"] = "Registered",
            ["oric.registrationDate"] = "1979-02-01",
            ["oric.size"] = "Large",
            ["oric.abn"] = "45449518275",
            ["oric.state"] = "NT",
            ["oric.postcode"] = "0871",
            ["oric.industrySectors"] = "Health care and health promotion > Medical clinic or services, Health care and health promotion, Health care and health promotion > Community and social wellbeing",
            ["oric.acncRegistered"] = "Yes",
            ["oric.financialYear"] = "2025",
            ["oric.totalIncome"] = ">=$5m",
            ["oric.totalAssets"] = ">=$2.5m",
            ["oric.employees"] = ">24",
            ["oric.registerUrl"] = "https://mycorp.oric.gov.au/public-register/public-register-details/?id=da6025c6-b605-f011-bae2-6045bde55d79",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["oric.registrationDate"]);
    }

    [Fact]
    public void DeregisteredCorporation_StoresStatusAndDateAndLeavesOutEmptyValues()
    {
        var http = Api(Deregistered);

        var result = Assert.Single(Run(Script, http, Values((Key, "3124"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["oric.icn"] = "3124",
            ["oric.name"] = "Ngwaui Jowan Aboriginal Corporation",
            ["oric.status"] = "Deregistered",
            ["oric.registrationDate"] = "1998-02-02",
            ["oric.deregistrationDate"] = "2004-06-02",
            ["oric.acncRegistered"] = "No",
            ["oric.registerUrl"] = "https://mycorp.oric.gov.au/public-register/public-register-details/?id=c2deb4cb-b605-f011-bae2-7c1e522a8ae7",
        }, Stringify(result.Data));
    }

    [Fact]
    public void NextYearsColumns_AreUsedWhenTheExtractHasThem()
    {
        var http = Api(Urapuntja.Replace("\"URL\"", "\"2026 Total Income\": \"<$100k\", \"2026 Total Assets\": \"0\", \"2026 Number of Employees\": \"1-5\", \"URL\""));

        var result = Assert.Single(Run(Script, http, Values((Key, "2"))));

        Assert.Equal("2026", result.Data["oric.financialYear"].ToString());
        Assert.Equal("<$100k", result.Data["oric.totalIncome"].ToString());
        Assert.Equal("0", result.Data["oric.totalAssets"].ToString());
        Assert.Equal("1-5", result.Data["oric.employees"].ToString());
    }

    [Theory]
    [InlineData("7581", "7581")]
    [InlineData("ICN 7581", "7581")]
    [InlineData("icn7581", "7581")]
    [InlineData("07581", "7581")]
    [InlineData("7 581", "7581")]
    public void NormalisesIcn(string icn, string expected)
    {
        var http = Api(Urapuntja);

        Run(Script, http, Values((Key, icn)));

        Assert.Equal(expected, (string)Filters(http.Requests.Last())["ICN"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("12345678")]
    [InlineData("ABN 45449518275")]
    [InlineData("abc")]
    public void NoValidIcn_ReturnsNoResultWithoutCallingTheApi(string icn)
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Empty(Run(Script, http, Values((Key, icn))));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", """{ "success": true, "result": { "records": [], "total": 0 } }""")]
    [InlineData("OK", """{ "success": true, "result": { "records": [{ "ICN": "20", "Corporation Name": "Other" }] } }""")]
    [InlineData("Conflict", """{ "success": false, "error": { "__type": "Validation Error" } }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", "not json")]
    public void SearchHasNoAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(request => request.Url.StartsWith(PackageShowUrl, StringComparison.Ordinal) ? Ok(Dataset) : Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "2")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "2")), cache));

        // The newest resource id is cached, the missing answer isn't
        Assert.Equal(1, http.Requests.Count(x => x.Url == PackageShowUrl));
        Assert.Equal(2, http.Requests.Count(x => x.Url.StartsWith(SearchUrl, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("OK", """{ "success": true, "result": { "resources": [{ "id": "a", "datastore_active": false, "created": "2026-01-01" }] } }""")]
    [InlineData("NotFound", "<!DOCTYPE html><html></html>")]
    [InlineData("InternalServerError", "")]
    public void NewestResourceUnknown_ReturnsNoResultWithoutSearchingAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "2")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "2")), cache));

        Assert.Equal(2, http.Requests.Count);
        Assert.All(http.Requests, x => Assert.Equal(PackageShowUrl, x.Url));
    }

    [Theory]
    [InlineData("TooManyRequests", false)]
    [InlineData("ServiceUnavailable", false)]
    [InlineData("TooManyRequests", true)]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus, bool onSearch)
    {
        var http = new FakeHttp(request => onSearch && request.Url == PackageShowUrl ? Ok(Dataset) : Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "2"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameIcnAgain_UsesCachedAnswer()
    {
        var http = Api(Urapuntja);
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "2")), cache);
        var second = Run(Script, http, Values((Key, "ICN 2")), cache);

        Assert.Equal(2, http.Requests.Count);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void OtherIcn_ReusesCachedResourceId()
    {
        var http = Api(Urapuntja);
        var cache = new FakeCache();

        Run(Script, http, Values((Key, "2")), cache);
        Run(Script, http, Values((Key, "3124")), cache);

        Assert.Equal(3, http.Requests.Count);
        Assert.Equal(1, http.Requests.Count(x => x.Url == PackageShowUrl));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Equal("[]", TestConnection(Script, http, [Key]));
        Assert.Empty(http.Requests);
    }
}
