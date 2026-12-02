using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CluedIn.ExternalSearch.Providers.RestApi.Models;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Croatian Court Register sample Process Script (docs/samples/sudreg-croatia) the same way
/// the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class SudregProcessScriptTests
{
    private const string OibKey = "organization.oib";
    private const string MbsKey = "organization.mbs";
    private const string ApiUrl = "https://sudreg-data.gov.hr/api/javni/detalji_subjekta";
    private const string TokenUrl = "https://sudreg-data.gov.hr/api/oauth/token";
    // The register's client IDs and secrets end with two dots
    private const string ClientIdAndSecret = "client-id..:client-secret..";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.sudreg-process-script.js");

    // Shaped like the detalji_subjekta schema (expand_relations=1) in the register's OpenAPI
    // specification; the company and values are made up
    private const string Company = """
        {
          "mbs": 80000014,
          "status": 1,
          "sud_nadlezan": { "sifra": 4, "naziv": "Trgovački sud u Zagrebu" },
          "oib": 12345678903,
          "mb": 3456789,
          "potpuni_mbs": "080000014",
          "potpuni_oib": "12345678903",
          "ino_podruznica": 0,
          "stecajna_masa": 0,
          "likvidacijska_masa": 0,
          "glavna_djelatnost": 3511,
          "datum_osnivanja": "1990-12-28T00:00:00Z",
          "vrijeme_zadnje_izmjene": "2026-11-30T10:15:00Z",
          "tvrtka": { "ime": "PRIMJER d.o.o. za proizvodnju električne energije", "naznaka_imena": "PRIMJER" },
          "skracena_tvrtka": { "ime": "PRIMJER d.o.o." },
          "sjediste": {
            "drzava": { "sifra": 191, "naziv": "Hrvatska", "oznaka_2": "HR", "oznaka_3": "HRV" },
            "sifra_zupanije": 21, "naziv_zupanije": "Grad Zagreb",
            "sifra_opcine": 133, "naziv_opcine": "Zagreb",
            "sifra_naselja": 1234, "naziv_naselja": "Zagreb",
            "ulica": "Ulica grada Vukovara", "kucni_broj": 37, "kucni_podbroj": "A",
            "postanski_broj": 10000
          },
          "email_adrese": [{ "email_adresa_rbr": 1, "adresa": "info@primjer.hr" }, { "email_adresa_rbr": 2, "adresa": "uprava@primjer.hr" }],
          "pravni_oblik": { "vrsta_pravnog_oblika": { "sifra": 2, "naziv": "društvo s ograničenom odgovornošću", "kratica": "d.o.o." } },
          "pretezita_djelatnost": { "nacionalna_klasifikacija_djelatnosti": { "sifra": "35.11", "puni_naziv": "Proizvodnja električne energije", "verzija": "NKD 2007" } },
          "temeljni_kapitali": [{ "temeljni_kapital_rbr": 1, "valuta": { "sifra": 978, "naziv": "EUR" }, "iznos": 2500.5 }],
          "gfi": [{ "godina": 2025 }],
          "promjene": []
        }
        """;

    /// <summary>Answers the token endpoint with a new token each time, and the API with <paramref name="api"/>.</summary>
    private static FakeHttp Http(Func<SentRequest, ResponseDto> api)
    {
        var tokens = 0;
        return new FakeHttp(r => r.Url == TokenUrl
            ? Ok($$"""{ "access_token": "token-{{++tokens}}", "token_type": "bearer", "expires_in": 21600 }""")
            : api(r));
    }

    private static string Url(string type, string value)
        => $"{ApiUrl}?tip_identifikatora={type}&identifikator={value}&expand_relations=1";

    [Fact]
    public void RegisteredCompany_GetsTokenThenReturnsSudregProperties()
    {
        var http = Http(_ => Ok(Company));

        var results = Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret);

        Assert.Equal(2, http.Requests.Count);
        var tokenRequest = http.Requests[0];
        Assert.Equal(TokenUrl, tokenRequest.Url);
        Assert.Equal("POST", tokenRequest.Method);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(ClientIdAndSecret)), tokenRequest.Header("Authorization"));
        Assert.Equal("grant_type=client_credentials", (string)tokenRequest.Body);

        var apiRequest = http.Requests[1];
        Assert.Equal(Url("oib", "12345678903"), apiRequest.Url);
        Assert.Equal("GET", apiRequest.Method);
        Assert.Equal("Bearer token-1", apiRequest.Header("Authorization"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["sudreg.mbs"] = "080000014",
            ["sudreg.oib"] = "12345678903",
            ["sudreg.name"] = "PRIMJER d.o.o. za proizvodnju električne energije",
            ["sudreg.shortName"] = "PRIMJER d.o.o.",
            ["sudreg.legalForm"] = "društvo s ograničenom odgovornošću",
            ["sudreg.legalFormCode"] = "d.o.o.",
            ["sudreg.address"] = "Ulica grada Vukovara 37A, 10000 Zagreb",
            ["sudreg.postalCode"] = "10000",
            ["sudreg.city"] = "Zagreb",
            ["sudreg.municipality"] = "Zagreb",
            ["sudreg.county"] = "Grad Zagreb",
            ["sudreg.countryCode"] = "HR",
            ["sudreg.industryCode"] = "35.11",
            ["sudreg.industry"] = "Proizvodnja električne energije",
            ["sudreg.email"] = "info@primjer.hr",
            ["sudreg.shareCapital"] = "2500.5",
            ["sudreg.shareCapitalCurrency"] = "EUR",
            ["sudreg.foundationDate"] = "1990-12-28",
            ["sudreg.court"] = "Trgovački sud u Zagrebu",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["sudreg.foundationDate"]);
    }

    [Fact]
    public void DeletedCompanyInBankruptcy_StoresProceedingAndDeletion()
    {
        var http = Http(_ => Ok("""
            {
              "mbs": 80000014, "oib": 12345678903, "status": 1,
              "datum_brisanja": "2024-03-09T00:00:00Z",
              "tvrtka": { "ime": "STARA TVRTKA d.o.o. u stečaju" },
              "postupak": { "postupak": { "znacenje": "Stečaj" }, "datum_stecaja": "2023-10-02T00:00:00Z" }
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));

        Assert.Equal(new Dictionary<string, string>
        {
            ["sudreg.mbs"] = "080000014",
            ["sudreg.oib"] = "12345678903",
            ["sudreg.name"] = "STARA TVRTKA d.o.o. u stečaju",
            ["sudreg.proceeding"] = "Stečaj",
            ["sudreg.bankruptcyDate"] = "2023-10-02",
            ["sudreg.deleted"] = "True",
            ["sudreg.deletionDate"] = "2024-03-09",
        }, Stringify(result.Data));
    }

    [Fact]
    public void ResponseWithHistory_UsesTheCurrentRows()
    {
        var http = Http(_ => Ok("""
            {
              "mbs": 80000014, "potpuni_mbs": "080000014", "potpuni_oib": "12345678903",
              "tvrtka": { "tvrtka_povijest_ex": [
                { "status": 0, "prbu_od": 1, "prbu_do": 5, "ime": "OLD NAME d.o.o." },
                { "status": 1, "prbu_od": 6, "ime": "NEW NAME d.o.o." }
              ] },
              "email_adrese": { "email_adrese_povijest_ex": [
                { "status": 0, "adresa": "old@primjer.hr" },
                { "status": 1, "adresa": "new@primjer.hr" }
              ] }
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));

        Assert.Equal("NEW NAME d.o.o.", result.Data["sudreg.name"].ToString());
        Assert.Equal("new@primjer.hr", result.Data["sudreg.email"].ToString());
    }

    [Theory]
    [InlineData("12345678903")]
    [InlineData("HR12345678903")]
    [InlineData("hr 123 4567 8903")]
    [InlineData("12345-678-903")]
    public void NormalisesOib(string oib)
    {
        var http = Http(_ => Ok(Company));

        Run(Script, http, Values((OibKey, oib)), apiKey: ClientIdAndSecret);

        Assert.Equal(Url("oib", "12345678903"), http.Requests.Single(r => r.Url != TokenUrl).Url);
    }

    [Theory]
    [InlineData("080000014", "080000014")]
    [InlineData("80000014", "080000014")]
    [InlineData("MBS 080000014", "080000014")]
    [InlineData("080 000 014", "080000014")]
    public void NoValidOib_LooksUpTheMbs(string mbs, string expected)
    {
        var http = Http(_ => Ok(Company));

        Run(Script, http, Values((OibKey, "12345678900"), (MbsKey, mbs)), apiKey: ClientIdAndSecret);

        Assert.Equal(Url("mbs", expected), http.Requests.Single(r => r.Url != TokenUrl).Url);
    }

    [Fact]
    public void ValidOib_IsPreferredToTheMbs()
    {
        var http = Http(_ => Ok(Company));

        Run(Script, http, Values((OibKey, "12345678903"), (MbsKey, "080000014")), apiKey: ClientIdAndSecret);

        Assert.Equal(Url("oib", "12345678903"), http.Requests.Single(r => r.Url != TokenUrl).Url);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("12345678900", null)] // wrong check digit
    [InlineData("1234567890", null)] // 10 digits
    [InlineData("SI12345678903", null)]
    [InlineData(null, "0000000000")] // 10 digits
    [InlineData(null, "000000000")]
    [InlineData(null, "08000001X")]
    public void NoValidOibOrMbs_ReturnsNoResultWithoutCallingTheApi(string oib, string mbs)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((OibKey, oib), (MbsKey, mbs)), apiKey: ClientIdAndSecret);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("client-id-only")]
    [InlineData("client-id:")]
    public void NoCredentials_ReturnsNoResultWithoutCallingTheApi(string apiKey)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((OibKey, "12345678903")), apiKey: apiKey);

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void RejectedClientIdAndSecret_FailsTheRecord()
    {
        // Observed from the real token endpoint with unknown credentials
        var http = new FakeHttp(r => r.Url == TokenUrl
            ? Respond("Unauthorized", """{ "code": "Unauthorized", "message": "Unauthorized", "type": "tag:oracle.com,2020:error/Unauthorized", "instance": "tag:oracle.com,2020:ecid/RYthP5wNrRK8PMI_gYEcSQ" }""")
            : Ok(Company));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));

        Assert.Contains("rejected the client ID and secret in the API Key field", ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
        Assert.Single(http.Requests);
    }

    [Fact]
    public void RejectedAccessToken_GetsNewTokenOnceThenFailsTheRecord()
    {
        // Observed from the real API with a token it doesn't accept. It also happens before the
        // registration e-mail has been confirmed.
        var http = Http(_ => Respond("Unauthorized", """{ "code": "Unauthorized", "message": "Unauthorized", "type": "tag:oracle.com,2020:error/Unauthorized" }"""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));

        Assert.Contains("rejected the credentials in the API Key field", ex.Message);
        Assert.Contains("confirm your registration e-mail", ex.Message);
        Assert.Equal(new[] { TokenUrl, ApiUrl, TokenUrl, ApiUrl }, http.Requests.Select(r => r.Url.Split('?')[0]));
    }

    [Fact]
    public void ExpiredCachedToken_IsReplacedOnce()
    {
        var http = Http(r => r.Header("Authorization") == "Bearer token-1" ? Respond("Unauthorized", "") : Ok(Company));

        var result = Assert.Single(Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));

        Assert.Equal("PRIMJER d.o.o.", result.Data["sudreg.shortName"].ToString());
        Assert.Equal("Bearer token-2", http.Requests[3].Header("Authorization"));
    }

    [Fact]
    public void Token_IsReusedForTheNextRecord()
    {
        var http = Http(_ => Ok(Company));
        var cache = new FakeCache();

        Run(Script, http, Values((OibKey, "12345678903")), cache, ClientIdAndSecret);
        Run(Script, http, Values((OibKey, "98765432106")), cache, ClientIdAndSecret);

        Assert.Single(http.Requests, r => r.Url == TokenUrl);
        Assert.All(http.Requests.Where(r => r.Url != TokenUrl), r => Assert.Equal("Bearer token-1", r.Header("Authorization")));
    }

    [Theory]
    // From the register's OpenAPI specification: no rows found, and an unexpected error
    [InlineData("BadRequest", """[{ "error_code": 505, "error_message": "Vaš zahtjev nije vratio ni jedan redak", "log_id": 361 }]""")]
    [InlineData("BadRequest", """{ "error_code": 505, "error_message": "Vaš zahtjev nije vratio ni jedan redak", "log_id": 361 }""")]
    [InlineData("InternalServerError", """[{ "error_code": 999, "error_message": "Došlo je do neočekivane greške u radu sustava, obavijestite službu za korisnike.", "log_id": 362 }]""")]
    [InlineData("NotFound", """{ "code": "NotFound", "message": "Not Found" }""")]
    [InlineData("OK", "{}")]
    [InlineData("OK", "not json")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = Http(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((OibKey, "12345678903")), cache, ClientIdAndSecret));
        Assert.Empty(Run(Script, http, Values((OibKey, "12345678903")), cache, ClientIdAndSecret));

        Assert.Equal(2, http.Requests.Count(r => r.Url != TokenUrl));
    }

    [Fact]
    public void TokenEndpointUnavailable_ReturnsNoResult()
    {
        var http = new FakeHttp(r => r.Url == TokenUrl ? Respond("ServiceUnavailable", "<html>down</html>") : Ok(Company));

        Assert.Empty(Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));
        Assert.Single(http.Requests);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = Http(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((OibKey, "12345678903")), apiKey: ClientIdAndSecret));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameEntityAgain_UsesCachedAnswer()
    {
        var http = Http(_ => Ok(Company));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((OibKey, "12345678903")), cache, ClientIdAndSecret);
        var second = Run(Script, http, Values((OibKey, "HR12345678903")), cache, ClientIdAndSecret);

        Assert.Single(http.Requests, r => r.Url != TokenUrl);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        var response = TestConnection(Script, http, [OibKey, MbsKey], ClientIdAndSecret);

        Assert.Equal("[]", response);
        Assert.Empty(http.Requests);
    }
}
