using System.Collections.Generic;
using System.Linq;
using Jint.Runtime;
using Newtonsoft.Json.Linq;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the SEC EDGAR sample Process Script (docs/samples/sec-edgar-united-states) the same way
/// the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class EdgarProcessScriptTests
{
    private const string Key = "organization.cik";
    private const string Url = "https://data.sec.gov/submissions/CIK";
    private const string UserAgent = "Contoso Ltd data-team@contoso.com";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string PublishedScript = ReadEmbeddedScript("Samples.edgar-process-script.js");

    // The published script with USER_AGENT filled in, as a user has to do before using it
    private static readonly string Script = PublishedScript.Replace(
        "const USER_AGENT = \"\";",
        $"const USER_AGENT = \"{UserAgent}\";");

    // Shortened from a real response for CIK 0000320193 (filings.recent has up to 1,000 entries
    // in each array; see LargeResponse_StaysWithinTheEnginesStatementLimit)
    private const string Apple = """
        {
          "cik": "0000320193",
          "entityType": "operating",
          "sic": "3571",
          "sicDescription": "Electronic Computers",
          "ownerOrg": "06 Technology",
          "insiderTransactionForOwnerExists": 0,
          "insiderTransactionForIssuerExists": 1,
          "name": "Apple Inc.",
          "tickers": ["AAPL"],
          "exchanges": ["Nasdaq"],
          "ein": "942404110",
          "lei": null,
          "description": "",
          "website": "",
          "investorWebsite": "",
          "category": "Large accelerated filer",
          "fiscalYearEnd": "0925",
          "stateOfIncorporation": "CA",
          "stateOfIncorporationDescription": "CA",
          "addresses": {
            "mailing": { "street1": "ONE APPLE PARK WAY", "street2": null, "city": "CUPERTINO", "stateOrCountry": "CA", "zipCode": "95014", "stateOrCountryDescription": "CA", "isForeignLocation": 0, "foreignStateTerritory": null, "country": null, "countryCode": null },
            "business": { "street1": "ONE APPLE PARK WAY", "street2": null, "city": "CUPERTINO", "stateOrCountry": "CA", "zipCode": "95014", "stateOrCountryDescription": "CA", "isForeignLocation": null, "foreignStateTerritory": null, "country": null, "countryCode": null }
          },
          "phone": "(408) 996-1010",
          "flags": "",
          "formerNames": [
            { "name": "APPLE INC", "from": "2007-01-10T05:00:00.000Z", "to": "2019-08-05T04:00:00.000Z" },
            { "name": "APPLE COMPUTER INC", "from": "1994-01-26T05:00:00.000Z", "to": "2007-01-04T05:00:00.000Z" },
            { "name": "APPLE COMPUTER INC/ FA", "from": "1997-07-28T04:00:00.000Z", "to": "1997-07-28T04:00:00.000Z" }
          ],
          "filings": {
            "recent": {
              "accessionNumber": ["0001140361-26-043120", "0000320193-26-000105"],
              "filingDate": ["2026-11-30", "2026-10-31"],
              "reportDate": ["2026-11-26", "2026-09-27"],
              "acceptanceDateTime": ["2026-11-30T18:30:05.000Z", "2026-10-31T06:01:26.000Z"],
              "form": ["4", "10-K"],
              "primaryDocument": ["xslF345X05/form4.xml", "aapl-20260927.htm"]
            },
            "files": [{ "name": "CIK0000320193-submissions-001.json", "filingCount": 1182, "filingFrom": "1994-01-26", "filingTo": "2014-06-23" }]
          }
        }
        """;

    // Shortened from a real response for CIK 0001094517 (a foreign private issuer)
    private const string Toyota = """
        {
          "cik": "0001094517",
          "entityType": "other",
          "sic": "3711",
          "sicDescription": "Motor Vehicles & Passenger Car Bodies",
          "name": "TOYOTA MOTOR CORP/",
          "tickers": ["TM", "TOYOF"],
          "exchanges": ["NYSE", "OTC"],
          "ein": "000000000",
          "lei": null,
          "website": "",
          "category": "Large accelerated filer",
          "fiscalYearEnd": "0331",
          "stateOfIncorporation": "M0",
          "stateOfIncorporationDescription": "Japan",
          "addresses": {
            "mailing": { "street1": "1 TOYOTA CHO TOYOTA CITY", "street2": "AICHI PREFECTURE 471-8571", "city": "JAPAN", "stateOrCountry": "M0", "zipCode": "00000", "stateOrCountryDescription": "Japan" },
            "business": { "street1": "1 TOYOTA CHO TOYOTA CITY", "street2": "AICHI PREFECTURE 471-8571", "city": "JAPAN", "stateOrCountry": "M0", "zipCode": "00000", "stateOrCountryDescription": "Japan" }
          },
          "phone": "81-565-28-2121",
          "formerNames": [],
          "filings": { "recent": { "filingDate": [], "form": [] }, "files": [] }
        }
        """;

    // The S3 error EDGAR returns for a CIK it doesn't have (seen live)
    private const string NoSuchKey = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Error><Code>NoSuchKey</Code><Message>The specified key does not exist.</Message><Key>submissions/CIK0000000001.json</Key></Error>
        """;

    [Fact]
    public void RegisteredCompany_GetsSubmissionsAndReturnsEdgarProperties()
    {
        var http = new FakeHttp(_ => Ok(Apple));

        var results = Run(Script, http, Values((Key, "0000320193")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "0000320193.json", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Equal(UserAgent, request.Header("User-Agent"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["edgar.cik"] = "0000320193",
            ["edgar.name"] = "Apple Inc.",
            ["edgar.entityType"] = "operating",
            ["edgar.category"] = "Large accelerated filer",
            ["edgar.sicCode"] = "3571",
            ["edgar.sicDescription"] = "Electronic Computers",
            ["edgar.tickers"] = "AAPL",
            ["edgar.exchanges"] = "Nasdaq",
            ["edgar.ein"] = "942404110",
            ["edgar.stateOfIncorporation"] = "CA",
            ["edgar.fiscalYearEnd"] = "0925",
            ["edgar.businessAddress"] = "ONE APPLE PARK WAY, CUPERTINO, CA 95014",
            ["edgar.mailingAddress"] = "ONE APPLE PARK WAY, CUPERTINO, CA 95014",
            ["edgar.phone"] = "(408) 996-1010",
            ["edgar.formerNames"] = "APPLE INC; APPLE COMPUTER INC; APPLE COMPUTER INC/ FA",
            ["edgar.latestFilingDate"] = "2026-11-30",
            ["edgar.latestFilingForm"] = "4",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime or number by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["edgar.latestFilingDate"]);
        Assert.IsType<string>(result.Data["edgar.fiscalYearEnd"]);
    }

    [Fact]
    public void ForeignCompany_UsesCountryDescriptionAndLeavesOutEmptyValues()
    {
        var http = new FakeHttp(_ => Ok(Toyota));

        var result = Assert.Single(Run(Script, http, Values((Key, "1094517"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["edgar.cik"] = "0001094517",
            ["edgar.name"] = "TOYOTA MOTOR CORP/",
            ["edgar.entityType"] = "other",
            ["edgar.category"] = "Large accelerated filer",
            ["edgar.sicCode"] = "3711",
            ["edgar.sicDescription"] = "Motor Vehicles & Passenger Car Bodies",
            ["edgar.tickers"] = "TM; TOYOF",
            ["edgar.exchanges"] = "NYSE; OTC",
            ["edgar.stateOfIncorporation"] = "Japan",
            ["edgar.fiscalYearEnd"] = "0331",
            ["edgar.businessAddress"] = "1 TOYOTA CHO TOYOTA CITY, AICHI PREFECTURE 471-8571, JAPAN",
            ["edgar.mailingAddress"] = "1 TOYOTA CHO TOYOTA CITY, AICHI PREFECTURE 471-8571, JAPAN",
            ["edgar.phone"] = "81-565-28-2121",
        }, Stringify(result.Data));
    }

    [Fact]
    public void LargeResponse_StaysWithinTheEnginesStatementLimit()
    {
        // A real submissions file has 1,000 entries in each of the 16 filings.recent arrays (about
        // 160 KB). The script must not loop over them: the engine allows 10,000 statements.
        var company = JObject.Parse(Apple);
        var recent = new JObject();
        foreach (var field in new[] { "accessionNumber", "filingDate", "reportDate", "acceptanceDateTime", "act", "form", "fileNumber", "filmNumber", "items", "core_type", "size", "isXBRL", "isInlineXBRL", "isXBRLNumeric", "primaryDocument", "primaryDocDescription" })
        {
            recent[field] = new JArray(Enumerable.Range(0, 1000).Select(i => field == "filingDate" ? $"2026-{11 - i % 11:00}-{1 + i % 28:00}" : $"{field}-{i:0000}-value"));
        }
        company["filings"]["recent"] = recent;
        var body = company.ToString();
        Assert.True(body.Length > 150_000);

        var http = new FakeHttp(_ => Ok(body));

        var result = Assert.Single(Run(Script, http, Values((Key, "320193"))));

        Assert.Equal("2026-11-01", result.Data["edgar.latestFilingDate"]);
        Assert.Equal("form-0000-value", result.Data["edgar.latestFilingForm"]);
    }

    [Theory]
    [InlineData("0000320193")]
    [InlineData("320193")]
    [InlineData("CIK0000320193")]
    [InlineData("cik 320193")]
    [InlineData("0000-320-193")]
    [InlineData(" 320193 ")]
    public void NormalisesCik(string cik)
    {
        var http = new FakeHttp(_ => Ok(Apple));

        Run(Script, http, Values((Key, cik)));

        Assert.Equal(Url + "0000320193.json", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0000000000")]
    [InlineData("12345678901")] // 11 digits
    [InlineData("US0378331005")] // an ISIN, not a CIK
    [InlineData("AAPL")]
    [InlineData("DummyTestValue")]
    public void NoValidCik_ReturnsNoResultWithoutCallingTheApi(string cik)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, cik)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void UserAgentNotSet_ReturnsNoResultWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(PublishedScript, http, Values((Key, "320193")));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("NotFound", NoSuchKey)]
    [InlineData("InternalServerError", "")]
    [InlineData("ServiceUnavailable", "<html>maintenance</html>")]
    [InlineData("OK", "not json")]
    [InlineData("OK", """{ "something": "else" }""")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "320193")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same CIK calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "320193")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("TooManyRequests", "")]
    [InlineData("Forbidden", "<html><head><title>SEC.gov | Request Rate Threshold Exceeded</title></head></html>")]
    public void RateLimited_ThrowsErrorTheEnricherRetries(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "320193"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void UndeclaredUserAgentRejected_FailsTheRecordWithAClearMessage()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", "<html><head><title>SEC.gov | Your Request Originates from an Undeclared Automated Tool</title></head></html>"));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "320193"))));

        Assert.Contains("USER_AGENT", ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameCikAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Apple));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "0000320193")), cache);
        var second = Run(Script, http, Values((Key, "CIK 320193")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
        // The cache holds the mapped properties, not the whole (large) response
        Assert.DoesNotContain("filings", (string)cache.Get("edgar:0000320193"));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Equal("[]", TestConnection(Script, http, [Key]));
        Assert.Equal("[]", TestConnection(PublishedScript, http, [Key]));
        Assert.Empty(http.Requests);
    }
}
