using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Texas Comptroller (franchise taxpayers) sample Process Script (docs/samples/comptroller-texas)
/// the same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real
/// data.texas.gov API.
/// </summary>
public class TexasProcessScriptTests
{
    private const string Key = "organization.texasTaxpayerNumber";
    private const string Url = "https://data.texas.gov/resource/9cir-efmm.json?$where=starts_with(taxpayer_number,'17424878340')";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.texas-process-script.js");

    // A real row for taxpayer number 17424878340 (Dell Inc.)
    private const string DellRow = """
        {"taxpayer_number":"17424878340","taxpayer_name":"DELL INC.","taxpayer_address":"ONE DELL WAY RR1-35 TAX DEPT","taxpayer_city":"AUSTIN","taxpayer_state":"TX","taxpayer_zip":"78714","taxpayer_county_code":"227","taxpayer_organizational_type":"CF","record_type_code":"V","responsibility_beginning_date":"1987-10-27T00:00:00.000","secretary_of_state_sos_or_coa_file_number":"0007444706","sos_charter_date":"1987-10-27T00:00:00.000","sos_status_date":"1987-10-27T00:00:00.000","sos_status_code":"A","right_to_transact_business_code":"A","_621111":"551112"}
        """;

    // A real row padded with spaces, as a few hundred rows in the dataset are (First Hartford Corporation)
    private const string PaddedRow = """
        {"taxpayer_number":"17424878340 ","taxpayer_name":"FIRST HARTFORD CORPORATION ","taxpayer_address":"149 COLONIAL RD ","taxpayer_city":"MANCHESTER ","taxpayer_state":"CT ","taxpayer_zip":"06042 ","taxpayer_county_code":"0","taxpayer_organizational_type":"CF ","record_type_code":"X ","responsibility_beginning_date":"2008-01-01T00:00:00.000","secretary_of_state_sos_or_coa_file_number":"  ","sos_status_code":"  ","right_to_transact_business_code":"A ","current_exempt_reason_code":"  ","_621111":"  "}
        """;

    private static string Rows(params string[] rows) => "[" + string.Join(",", rows) + "]";

    private static string Row(string sosStatus, string rightToTransact, string statusDate, string name = "ACME INC.")
        => $$"""{"taxpayer_number":"17424878340","taxpayer_name":"{{name}}","taxpayer_organizational_type":"CF","record_type_code":"V","secretary_of_state_sos_or_coa_file_number":"0800190563","sos_status_date":"{{statusDate}}T00:00:00.000","sos_status_code":"{{sosStatus}}","right_to_transact_business_code":"{{rightToTransact}}"}""";

    [Fact]
    public void ActiveTaxpayer_GetsRowAndReturnsTexasProperties()
    {
        var http = new FakeHttp(_ => Ok(Rows(DellRow)));

        var results = Run(Script, http, Values((Key, "17424878340")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url, request.Url);
        Assert.Equal("GET", request.Method);
        Assert.Null(request.Header("X-App-Token"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["texas.taxpayerNumber"] = "17424878340",
            ["texas.name"] = "DELL INC.",
            ["texas.address"] = "ONE DELL WAY RR1-35 TAX DEPT",
            ["texas.city"] = "AUSTIN",
            ["texas.state"] = "TX",
            ["texas.zipCode"] = "78714",
            ["texas.countyCode"] = "227",
            ["texas.organizationType"] = "FOREIGN PROFIT CORPORATION",
            ["texas.organizationTypeCode"] = "CF",
            ["texas.sosFileNumber"] = "0007444706",
            ["texas.sosFileNumberType"] = "SOS certificate of authority (COA) file number",
            ["texas.sosCharterDate"] = "1987-10-27",
            ["texas.sosStatus"] = "Active",
            ["texas.sosStatusCode"] = "A",
            ["texas.sosStatusDate"] = "1987-10-27",
            ["texas.rightToTransactBusiness"] = "Active",
            ["texas.responsibilityBeginDate"] = "1987-10-27",
            ["texas.naicsCode"] = "551112",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["texas.sosCharterDate"]);
    }

    [Fact]
    public void PaddedValues_AreTrimmedAndEmptyOnesLeftOut()
    {
        var http = new FakeHttp(_ => Ok(Rows(PaddedRow)));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "17424878340")))).Data);

        Assert.Equal(new Dictionary<string, string>
        {
            ["texas.taxpayerNumber"] = "17424878340",
            ["texas.name"] = "FIRST HARTFORD CORPORATION",
            ["texas.address"] = "149 COLONIAL RD",
            ["texas.city"] = "MANCHESTER",
            ["texas.state"] = "CT",
            ["texas.zipCode"] = "06042",
            ["texas.countyCode"] = "0",
            ["texas.organizationType"] = "FOREIGN PROFIT CORPORATION",
            ["texas.organizationTypeCode"] = "CF",
            ["texas.rightToTransactBusiness"] = "Active",
            ["texas.responsibilityBeginDate"] = "2008-01-01",
        }, data);
    }

    [Fact]
    public void ExemptNonProfit_GetsExemptionAndSosFileNumberType()
    {
        // A real row for taxpayer number 17601166824, with the number replaced
        var http = new FakeHttp(_ => Ok("""
            [{"taxpayer_number":"17424878340","taxpayer_name":"EXXON ANNUITANT CLUB OF NORTHWEST HOUSTON","taxpayer_organizational_type":"CN","record_type_code":"U","secretary_of_state_sos_or_coa_file_number":"0073451001","sos_charter_date":"1985-01-07T00:00:00.000","sos_status_date":"2008-05-07T00:00:00.000","sos_status_code":"R","right_to_transact_business_code":"A","current_exempt_reason_code":"23","exempt_begin_date":"1985-01-07T00:00:00.000"}]
            """));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "17424878340")))).Data);

        Assert.Equal("TEXAS NON-PROFIT CORPORATION", data["texas.organizationType"]);
        Assert.Equal("SOS file number", data["texas.sosFileNumberType"]);
        Assert.Equal("Reinstated", data["texas.sosStatus"]);
        Assert.Equal("23", data["texas.exemptReasonCode"]);
        Assert.Equal("1985-01-07", data["texas.exemptBeginDate"]);
    }

    [Fact]
    public void UnknownCodes_KeepTheCodeWithoutALabel()
    {
        var http = new FakeHttp(_ => Ok("""
            [{"taxpayer_number":"17424878340","taxpayer_name":"ACME","taxpayer_organizational_type":"QQ","record_type_code":"Q","secretary_of_state_sos_or_coa_file_number":"1","sos_status_code":"Q","right_to_transact_business_code":"Q","current_exempt_reason_code":"00"}]
            """));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "17424878340")))).Data);

        Assert.Equal("QQ", data["texas.organizationTypeCode"]);
        Assert.Equal("Q", data["texas.sosStatusCode"]);
        Assert.False(data.ContainsKey("texas.organizationType"));
        Assert.False(data.ContainsKey("texas.sosFileNumberType"));
        Assert.False(data.ContainsKey("texas.sosStatus"));
        Assert.False(data.ContainsKey("texas.rightToTransactBusiness"));
        Assert.False(data.ContainsKey("texas.exemptReasonCode"));
    }

    [Fact]
    public void AppToken_IsSentWhenTheApiKeyFieldHasOne()
    {
        var http = new FakeHttp(_ => Ok(Rows(DellRow)));

        Run(Script, http, Values((Key, "17424878340")), apiKey: "my-app-token");

        Assert.Equal("my-app-token", Assert.Single(http.Requests).Header("X-App-Token"));
    }

    [Fact]
    public void RejectedAppToken_ThrowsErrorThatIsNotRetried()
    {
        var http = new FakeHttp(_ => Respond("Forbidden", """{ "code": "permission_denied", "error": true, "message": "Invalid app_token specified" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "17424878340")), apiKey: "bogus"));

        Assert.Contains("app token", ex.ToString());
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("17424878340")]
    [InlineData(" 17424878340 ")]
    [InlineData("1-74-2487834-0")]
    [InlineData("174 2487 8340")]
    [InlineData("174.2487.8340")]
    public void NormalisesTaxpayerNumber(string taxpayerNumber)
    {
        var http = new FakeHttp(_ => Ok(Rows(DellRow)));

        Run(Script, http, Values((Key, taxpayerNumber)));

        Assert.Equal(Url, Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1742487834")] // 10 digits
    [InlineData("174248783401")] // 12 digits
    [InlineData("00000000000")]
    [InlineData("1742487834X")]
    [InlineData("TX17424878340")]
    [InlineData("0007444706")] // a Secretary of State file number, not a taxpayer number
    public void NoValidTaxpayerNumber_ReturnsNoResultWithoutCallingTheApi(string taxpayerNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, taxpayerNumber)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void SeveralRows_ActiveRightToTransactThenActiveSosStatusThenLatestIsChosen()
    {
        var http = new FakeHttp(_ => Ok(Rows(
            Row("F", "N", "2025-01-01", "FORFEITED"),
            Row("A", "N", "2026-01-01", "NOT TRANSACTING"),
            Row("A", "A", "2003-04-03", "OLD"),
            Row("R", "A", "2010-08-12", "REINSTATED"),
            Row("W", "A", "2026-06-01", "WITHDRAWN"))));

        var data = Stringify(Assert.Single(Run(Script, http, Values((Key, "17424878340")))).Data);

        Assert.Equal("REINSTATED", data["texas.name"]);
        Assert.Equal("2010-08-12", data["texas.sosStatusDate"]);
    }

    [Fact]
    public void RowsForAnotherTaxpayerNumber_AreIgnored()
    {
        var http = new FakeHttp(_ => Ok("""[{"taxpayer_number":"17424878341","taxpayer_name":"OTHER"}]"""));

        Assert.Empty(Run(Script, http, Values((Key, "17424878340"))));
    }

    [Theory]
    [InlineData("OK", "[]")]
    [InlineData("BadRequest", """{ "error": true, "message": "Unrecognized arguments [taxpayer_numbr]" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("ServiceUnavailable", "<html>Service Unavailable</html>")]
    [InlineData("Forbidden", "<html>Forbidden</html>")] // no app token configured: not a key problem
    [InlineData("OK", "not json")]
    public void ApiCannotAnswerOrNotFound_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "17424878340")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "17424878340")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiThrottling_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "17424878340"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameTaxpayerNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Rows(DellRow)));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "17424878340")), cache);
        var second = Run(Script, http, Values((Key, "1-74-2487834-0")), cache);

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
