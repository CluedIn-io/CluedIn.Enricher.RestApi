using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the ARES (Czech Republic) sample Process Script (docs/samples/ares-czech-republic) the same
/// way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class AresProcessScriptTests
{
    private const string Key = "organization.ico";
    private const string Url = "https://ares.gov.cz/ekonomicke-subjekty-v-be/rest/ekonomicke-subjekty/";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.ares-process-script.js");

    // Shortened from a real response for 45274649
    private const string Cez = """
        {
          "ico": "45274649",
          "obchodniJmeno": "ČEZ, a. s.",
          "sidlo": {
            "kodStatu": "CZ",
            "nazevStatu": "Česká republika",
            "kodKraje": 19,
            "nazevKraje": "Hlavní město Praha",
            "nazevObce": "Praha",
            "nazevUlice": "Duhová",
            "cisloDomovni": 1444,
            "cisloOrientacni": 2,
            "nazevCastiObce": "Michle",
            "psc": 14000,
            "textovaAdresa": "Duhová 1444/2, Michle, 14000 Praha 4"
          },
          "pravniForma": "121",
          "financniUrad": "013",
          "datumVzniku": "1992-05-06",
          "datumAktualizace": "2026-11-10",
          "dic": "CZ45274649",
          "icoId": "45274649",
          "adresaDorucovaci": { "radekAdresy1": "Duhová 1444/2", "radekAdresy2": "Michle", "radekAdresy3": "14000 Praha 4" },
          "seznamRegistraci": { "stavZdrojeRos": "AKTIVNI", "stavZdrojeVr": "AKTIVNI", "stavZdrojeDph": "AKTIVNI" },
          "primarniZdroj": "ros"
        }
        """;

    private static readonly Dictionary<string, string> CezData = new()
    {
        ["ares.ico"] = "45274649",
        ["ares.name"] = "ČEZ, a. s.",
        ["ares.legalFormCode"] = "121",
        ["ares.vatNumber"] = "CZ45274649",
        ["ares.vatRegistered"] = "True",
        ["ares.address"] = "Duhová 1444/2, Michle, 14000 Praha 4",
        ["ares.municipality"] = "Praha",
        ["ares.postalCode"] = "14000",
        ["ares.region"] = "Hlavní město Praha",
        ["ares.countryCode"] = "CZ",
        ["ares.establishmentDate"] = "1992-05-06",
        ["ares.updateDate"] = "2026-11-10",
    };

    [Fact]
    public void RegisteredEntity_GetsEntityAndReturnsAresProperties()
    {
        var http = new FakeHttp(_ => Ok(Cez));

        var results = Run(Script, http, Values((Key, "45274649")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "45274649", request.Url);
        Assert.Equal("GET", request.Method);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(CezData, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["ares.establishmentDate"]);
    }

    [Theory]
    [InlineData("45274649", "45274649")]
    [InlineData("452 74 649", "45274649")]
    [InlineData("IČO: 45274649", "45274649")]
    [InlineData("ico 45274649", "45274649")]
    [InlineData("CZ45274649", "45274649")] // a company's DIČ
    [InlineData("177041", "00177041")] // leading zeros left out
    [InlineData("00177041", "00177041")]
    public void NormalisesIco(string ico, string expected)
    {
        var http = new FakeHttp(_ => Ok(Cez));

        Run(Script, http, Values((Key, ico)));

        Assert.Equal(Url + expected, Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("45274648")] // wrong check digit
    [InlineData("452746491")]
    [InlineData("CZ7501011234")] // a person's DIČ (birth number), not an IČO
    [InlineData("SK2020317068")]
    public void NoValidIco_ReturnsNoResultWithoutCallingTheApi(string ico)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, ico)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void DissolvedEntity_StoresDissolvedAndTerminationDate()
    {
        var http = new FakeHttp(_ => Ok("""
            {
              "ico": "45274649",
              "obchodniJmeno": "OLD COMPANY s.r.o. v likvidaci",
              "pravniForma": "112",
              "datumVzniku": "1995-01-01",
              "datumZaniku": "2020-06-30",
              "adresaDorucovaci": { "radekAdresy1": "Duhová 1444/2", "radekAdresy2": "14000 Praha 4" },
              "seznamRegistraci": { "stavZdrojeVr": "ZANIKLY", "stavZdrojeDph": "NEEXISTUJICI" }
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "45274649"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["ares.ico"] = "45274649",
            ["ares.name"] = "OLD COMPANY s.r.o. v likvidaci",
            ["ares.legalFormCode"] = "112",
            ["ares.vatRegistered"] = "False",
            ["ares.address"] = "Duhová 1444/2, 14000 Praha 4",
            ["ares.establishmentDate"] = "1995-01-01",
            ["ares.terminationDate"] = "2020-06-30",
            ["ares.dissolved"] = "True",
        }, Stringify(result.Data));
    }

    [Theory]
    // Real 404 response for an IČO that isn't in ARES
    [InlineData("NotFound", """{"kod":"NENALEZENO","popis":"Nebyl nalezen žádný subjekt, který by odpovídal zadaným hodnotám. Upravte parametry vyhledávání.|Záznam nenalezen","subKod":"VYSTUP_SUBJEKT_NENALEZEN"}""")]
    [InlineData("BadRequest", """{"kod":"CHYBA_VSTUPU","popis":"Položka 'ico' : nesplňuje regulární výraz [0-9]{8}","subKod":"VSTUP_NEVALIDNI_FORMAT_ICO"}""")]
    [InlineData("InternalServerError", """{"kod":"OBECNA_CHYBA","popis":"Chyba"}""")]
    [InlineData("ServiceUnavailable", "")]
    [InlineData("OK", "not json")]
    [InlineData("OK", "{}")]
    public void ApiCannotAnswer_ReturnsNoResult(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "45274649")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same number calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "45274649")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "45274649"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameIcoAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Cez));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "45274649")), cache);
        var second = Run(Script, http, Values((Key, "CZ 452 74 649")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(CezData, Stringify(Assert.Single(first).Data));
        Assert.Equal(CezData, Stringify(Assert.Single(second).Data));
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
