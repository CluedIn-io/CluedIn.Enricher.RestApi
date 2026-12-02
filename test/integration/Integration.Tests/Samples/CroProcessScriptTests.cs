using System;
using System.Collections.Generic;
using System.Text;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the CRO sample Process Script (docs/samples/cro-ireland) the same way the V2 REST API
/// enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class CroProcessScriptTests
{
    private const string Key = "organization.croNumber";
    private const string Url = "https://services.cro.ie/cws/company/";
    private const string ApiKey = "someone@example.com:00000000-0000-0000-0000-000000000000";

    private static readonly string ExpectedAuthorization = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(ApiKey));

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.cro-process-script.js");

    // A real company record from CRO Open Services (from a company search), for company 512080
    private const string GoogleCommerce = """
        {
          "company_num": 512080,
          "company_bus_ind": "C",
          "company_name": "GOOGLE COMMERCE LIMITED",
          "company_addr_1": "70 SIR JOHN ROGERSON'S QUAY",
          "company_addr_2": "DUBLIN 2.",
          "company_addr_3": "DUBLIN 2, DUBLIN, D02R296, IRELAND",
          "company_addr_4": "",
          "company_reg_date": "2012-04-18T00:00:00Z",
          "company_status_desc": "Normal ",
          "company_status_date": "2012-04-18T00:00:00Z",
          "last_ar_date": "2026-09-30T00:00:00Z",
          "next_ar_date": "2027-09-30T00:00:00Z",
          "last_acc_date": "2025-12-31T00:00:00Z",
          "comp_type_desc": "LTD - Private Company Limited by Shares",
          "company_type_code": 1153,
          "company_status_code": 1151,
          "place_of_business": "IRELAND",
          "eircode": "D02R296"
        }
        """;

    [Fact]
    public void RegisteredCompany_GetsCompanyAndReturnsCroProperties()
    {
        var http = new FakeHttp(_ => Ok(GoogleCommerce));

        var results = Run(Script, http, Values((Key, "512080")), apiKey: ApiKey);

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "512080/C?format=json&htmlEnc=0", request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Equal(ExpectedAuthorization, request.Header("Authorization"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["cro.companyNumber"] = "512080",
            ["cro.name"] = "GOOGLE COMMERCE LIMITED",
            ["cro.address"] = "70 SIR JOHN ROGERSON'S QUAY, DUBLIN 2., DUBLIN 2, DUBLIN, D02R296, IRELAND",
            ["cro.eircode"] = "D02R296",
            ["cro.companyType"] = "LTD - Private Company Limited by Shares",
            ["cro.companyTypeCode"] = "1153",
            ["cro.status"] = "Normal",
            ["cro.statusCode"] = "1151",
            ["cro.statusDate"] = "2012-04-18",
            ["cro.registrationDate"] = "2012-04-18",
            ["cro.lastAnnualReturnDate"] = "2026-09-30",
            ["cro.nextAnnualReturnDate"] = "2027-09-30",
            ["cro.lastAccountsDate"] = "2025-12-31",
            ["cro.placeOfBusiness"] = "IRELAND",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["cro.registrationDate"]);
    }

    [Fact]
    public void DissolvedCompany_LeavesOutEmptyValuesAndDefaultDates()
    {
        // A real response from CRO Open Services for company 83740
        var http = new FakeHttp(_ => Ok("""
            {"company_num":83740,"company_bus_ind":"c","company_name":"FOSTER WHEELER IRELAND LIMITED","company_addr_1":"C\/O COOPERS LYBRAND","company_addr_2":"FITZWILTON HOUSE","company_addr_3":"WILTON PLACE DUBLIN 2.","company_addr_4":"DUBLIN, DUBLIN, Ireland","company_reg_date":"1981-07-08T00:00:00Z","company_status_desc":"Dissolved","company_status_date":"1993-11-19T00:00:00Z","last_ar_date":"1988-12-31T00:00:00Z","next_ar_date":"2003-12-31T00:00:00Z","last_acc_date":"0001-01-01T00:00:00Z","comp_type_desc":"Private limited by shares","company_type_code":1119,"company_status_code":1158,"place_of_business":"Ireland","eircode":""}
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "83740")), apiKey: ApiKey));

        Assert.Equal(new Dictionary<string, string>
        {
            ["cro.companyNumber"] = "83740",
            ["cro.name"] = "FOSTER WHEELER IRELAND LIMITED",
            ["cro.address"] = "C/O COOPERS LYBRAND, FITZWILTON HOUSE, WILTON PLACE DUBLIN 2., DUBLIN, DUBLIN, Ireland",
            ["cro.companyType"] = "Private limited by shares",
            ["cro.companyTypeCode"] = "1119",
            ["cro.status"] = "Dissolved",
            ["cro.statusCode"] = "1158",
            ["cro.statusDate"] = "1993-11-19",
            ["cro.registrationDate"] = "1981-07-08",
            ["cro.lastAnnualReturnDate"] = "1988-12-31",
            ["cro.nextAnnualReturnDate"] = "2003-12-31",
            ["cro.placeOfBusiness"] = "Ireland",
        }, Stringify(result.Data));
    }

    [Theory]
    [InlineData("512080", "512080")]
    [InlineData("512 080", "512080")]
    [InlineData("0512080", "512080")]
    [InlineData("CRO 512080", "512080")]
    [InlineData("cro512080", "512080")]
    [InlineData("No. 512080", "512080")]
    [InlineData("8336", "8336")]
    public void NormalisesCompanyNumber(string companyNumber, string expected)
    {
        var http = new FakeHttp(_ => Ok(GoogleCommerce));

        Run(Script, http, Values((Key, companyNumber)), apiKey: ApiKey);

        Assert.Equal(Url + expected + "/C?format=json&htmlEnc=0", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("12345678")]
    [InlineData("IE6388047V")] // Irish VAT number, not a company number
    [InlineData("abc")]
    public void NoValidCompanyNumber_ReturnsNoResultWithoutCallingTheApi(string companyNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, companyNumber)), apiKey: ApiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("someone@example.com:")]
    public void NoCredentials_ReturnsNoResultWithoutCallingTheApi(string apiKey)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, "512080")), apiKey: apiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    // CRO answers an unknown number with a company whose values are empty
    [InlineData("OK", """{"company_num":0,"company_bus_ind":null,"company_name":null,"company_addr_1":null,"company_reg_date":"0001-01-01T00:00:00Z"}""")]
    [InlineData("OK", "[]")]
    [InlineData("OK", "<Company xmlns=\"services.cro.ie\"></Company>")]
    [InlineData("BadRequest", "")]
    [InlineData("InternalServerError", "")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "512080")), cache, ApiKey));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same number calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "512080")), cache, ApiKey));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    // Real 401 bodies: wrong email or key, and a key that isn't allowed to read this company
    [InlineData("Unauthorized", "<string xmlns=\"http://schemas.microsoft.com/2003/10/Serialization/\">Access denied.  Invalid API credentials in Header.</string>", "Invalid API credentials in Header.")]
    [InlineData("Unauthorized", "\"Authorization credentials are not valid\"", "Authorization credentials are not valid")]
    [InlineData("Forbidden", "", "HTTP Forbidden")]
    public void CredentialsRejected_ThrowsErrorThatIsNotRetried(string httpStatus, string content, string expectedReason)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "512080")), apiKey: "wrong@example.com:wrong"));

        Assert.Contains("rejected the credentials", ex.Message);
        Assert.Contains(expectedReason, ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("TooManyRequests")]
    [InlineData("ServiceUnavailable")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "512080")), apiKey: ApiKey));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(GoogleCommerce));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "512080")), cache, ApiKey);
        var second = Run(Script, http, Values((Key, "CRO 512 080")), cache, ApiKey);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [Key], ApiKey);

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
