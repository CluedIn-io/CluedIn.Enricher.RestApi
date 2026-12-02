using System.Collections.Generic;
using System.Linq;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Polish National Court Register (KRS) sample Process Script (docs/samples/krs-poland)
/// the same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the
/// real API.
/// </summary>
public class KrsProcessScriptTests
{
    private const string Key = "organization.krsNumber";
    private const string Url = "https://api-krs.ms.gov.pl/api/krs/OdpisAktualny/";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.krs-process-script.js");

    private static string UrlFor(string krsNumber, string register) => $"{Url}{krsNumber}?rejestr={register}&format=json";

    // Shortened from a real response for 0000028860 (rejestr=P)
    private const string Orlen = """
        {
          "odpis": {
            "rodzaj": "Aktualny",
            "naglowekA": {
              "rejestr": "RejP",
              "numerKRS": "0000028860",
              "dataCzasOdpisu": "02.12.2026 06:05:38",
              "stanZDnia": "30.11.2026",
              "dataRejestracjiWKRS": "19.07.2001",
              "numerOstatniegoWpisu": 222,
              "dataOstatniegoWpisu": "09.10.2026",
              "stanPozycji": 1
            },
            "dane": {
              "dzial1": {
                "danePodmiotu": {
                  "formaPrawna": "SPÓŁKA AKCYJNA",
                  "identyfikatory": { "regon": "61018820100000", "nip": "7740001454" },
                  "nazwa": "ORLEN SPÓŁKA AKCYJNA",
                  "czyProwadziDzialalnoscZInnymiPodmiotami": false,
                  "czyPosiadaStatusOPP": false
                },
                "siedzibaIAdres": {
                  "siedziba": { "kraj": "POLSKA", "wojewodztwo": "MAZOWIECKIE", "powiat": "M. PŁOCK", "gmina": "M. PŁOCK", "miejscowosc": "PŁOCK" },
                  "adres": { "ulica": "CHEMIKÓW", "nrDomu": "7", "miejscowosc": "PŁOCK", "kodPocztowy": "09-411", "poczta": "PŁOCK-BIAŁA", "kraj": "POLSKA" },
                  "adresPocztyElektronicznej": "ZARZAD@ORLEN.PL",
                  "adresStronyInternetowej": "WWW.ORLEN.PL"
                },
                "kapital": {
                  "wysokoscKapitaluZakladowego": { "wartosc": "1451177561,25", "waluta": "PLN" },
                  "lacznaLiczbaAkcjiUdzialow": "1160942049"
                }
              },
              "dzial2": {},
              "dzial3": {
                "przedmiotDzialalnosci": {
                  "przedmiotPrzewazajacejDzialalnosci": [
                    { "opis": "WYTWARZANIE I PRZETWARZANIE PRODUKTÓW RAFINACJI ROPY NAFTOWEJ ORAZ PRODUKTÓW Z PALIW KOPALNYCH", "kodDzial": "19", "kodKlasa": "20", "kodPodklasa": "Z" }
                  ],
                  "przedmiotPozostalejDzialalnosci": [
                    { "opis": "GÓRNICTWO GAZU ZIEMNEGO", "kodDzial": "06", "kodKlasa": "20", "kodPodklasa": "Z" }
                  ]
                }
              },
              "dzial4": {},
              "dzial5": {},
              "dzial6": {}
            }
          }
        }
        """;

    // Shortened from a real response for 0000030897 (rejestr=S)
    private const string Wosp = """
        {
          "odpis": {
            "rodzaj": "Aktualny",
            "naglowekA": { "rejestr": "RejS", "numerKRS": "0000030897", "dataRejestracjiWKRS": "25.07.2001", "dataOstatniegoWpisu": "03.04.2025" },
            "dane": {
              "dzial1": {
                "danePodmiotu": { "formaPrawna": "FUNDACJA", "identyfikatory": { "nip": "5213003700" }, "nazwa": "FUNDACJA WIELKA ORKIESTRA ŚWIĄTECZNEJ POMOCY", "czyPosiadaStatusOPP": true },
                "siedzibaIAdres": {
                  "siedziba": { "kraj": "POLSKA", "wojewodztwo": "MAZOWIECKIE", "powiat": "WARSZAWSKI", "gmina": "WARSZAWA-CENTRUM", "miejscowosc": "WARSZAWA" },
                  "adres": { "ulica": "DOMINIKAŃSKA", "nrDomu": "19 C", "miejscowosc": "WARSZAWA", "kodPocztowy": "02-738", "poczta": "WARSZAWA", "kraj": "POLSKA" },
                  "adresStronyInternetowej": "WWW.WOSP.ORG.PL"
                }
              },
              "dzial2": {}, "dzial3": {}, "dzial4": {}, "dzial5": {}, "dzial6": {}
            }
          }
        }
        """;

    // The API's 404 body (seen live)
    private const string NotFoundBody = """{ "type": "https://tools.ietf.org/html/rfc7231#section-6.5.4", "title": "Not Found", "status": 404 }""";

    [Fact]
    public void EntrepreneurInRegisterP_ReturnsKrsProperties()
    {
        var http = new FakeHttp(_ => Ok(Orlen));

        var results = Run(Script, http, Values((Key, "0000028860")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(UrlFor("0000028860", "P"), request.Url);
        Assert.Equal("GET", request.Method);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["krs.krsNumber"] = "0000028860",
            ["krs.register"] = "Entrepreneurs",
            ["krs.name"] = "ORLEN SPÓŁKA AKCYJNA",
            ["krs.legalForm"] = "SPÓŁKA AKCYJNA",
            ["krs.nip"] = "7740001454",
            ["krs.regon"] = "610188201",
            ["krs.address"] = "CHEMIKÓW 7, 09-411 PŁOCK-BIAŁA",
            ["krs.city"] = "PŁOCK",
            ["krs.voivodeship"] = "MAZOWIECKIE",
            ["krs.postalCode"] = "09-411",
            ["krs.country"] = "POLSKA",
            ["krs.website"] = "WWW.ORLEN.PL",
            ["krs.email"] = "ZARZAD@ORLEN.PL",
            ["krs.registrationDate"] = "2001-07-19",
            ["krs.lastEntryDate"] = "2026-10-09",
            ["krs.mainActivityCode"] = "19.20.Z",
            ["krs.mainActivity"] = "WYTWARZANIE I PRZETWARZANIE PRODUKTÓW RAFINACJI ROPY NAFTOWEJ ORAZ PRODUKTÓW Z PALIW KOPALNYCH",
            ["krs.shareCapital"] = "1451177561.25",
            ["krs.shareCapitalCurrency"] = "PLN",
            ["krs.publicBenefitOrganization"] = "False",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["krs.registrationDate"]);
    }

    [Fact]
    public void NotInRegisterP_LooksInRegisterS()
    {
        var http = new FakeHttp(r => r.Url.Contains("rejestr=S") ? Ok(Wosp) : Respond("NotFound", NotFoundBody));

        var result = Assert.Single(Run(Script, http, Values((Key, "30897"))));

        Assert.Equal(new[] { UrlFor("0000030897", "P"), UrlFor("0000030897", "S") }, http.Requests.Select(x => x.Url));
        Assert.Equal(new Dictionary<string, string>
        {
            ["krs.krsNumber"] = "0000030897",
            ["krs.register"] = "Associations",
            ["krs.name"] = "FUNDACJA WIELKA ORKIESTRA ŚWIĄTECZNEJ POMOCY",
            ["krs.legalForm"] = "FUNDACJA",
            ["krs.nip"] = "5213003700",
            ["krs.address"] = "DOMINIKAŃSKA 19 C, 02-738 WARSZAWA",
            ["krs.city"] = "WARSZAWA",
            ["krs.voivodeship"] = "MAZOWIECKIE",
            ["krs.postalCode"] = "02-738",
            ["krs.country"] = "POLSKA",
            ["krs.website"] = "WWW.WOSP.ORG.PL",
            ["krs.registrationDate"] = "2001-07-25",
            ["krs.lastEntryDate"] = "2025-04-03",
            ["krs.publicBenefitOrganization"] = "True",
        }, Stringify(result.Data));
    }

    [Fact]
    public void AddressWithoutStreet_UsesTownAndFlatNumberAndForeignCountry()
    {
        var body = Orlen.Replace(
            """{ "ulica": "CHEMIKÓW", "nrDomu": "7", "miejscowosc": "PŁOCK", "kodPocztowy": "09-411", "poczta": "PŁOCK-BIAŁA", "kraj": "POLSKA" }""",
            """{ "nrDomu": "12", "nrLokalu": "3", "miejscowosc": "ZAWADA", "kodPocztowy": "26-200", "poczta": "KOŃSKIE", "kraj": "NIEMCY" }""");
        var http = new FakeHttp(_ => Ok(body));

        var result = Assert.Single(Run(Script, http, Values((Key, "0000028860"))));

        Assert.Equal("ZAWADA 12/3, 26-200 KOŃSKIE, NIEMCY", result.Data["krs.address"]);
    }

    [Theory]
    [InlineData("0000028860")]
    [InlineData("28860")]
    [InlineData("KRS 0000028860")]
    [InlineData("krs0000028860")]
    [InlineData("0000 028 860")]
    [InlineData("0000-028-860")]
    public void NormalisesKrsNumber(string krsNumber)
    {
        var http = new FakeHttp(_ => Ok(Orlen));

        Run(Script, http, Values((Key, krsNumber)));

        Assert.Equal(UrlFor("0000028860", "P"), Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("0000000000")]
    [InlineData("12345678901")] // 11 digits
    [InlineData("PL7740001454")]
    [InlineData("DummyTestValue")]
    public void NoValidKrsNumber_ReturnsNoResultWithoutCallingTheApi(string krsNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, krsNumber)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void NotInEitherRegister_ReturnsNoResultAndIsNotCached()
    {
        var http = new FakeHttp(_ => Respond("NotFound", NotFoundBody));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "9999999999")), cache));
        Assert.Equal(new[] { UrlFor("9999999999", "P"), UrlFor("9999999999", "S") }, http.Requests.Select(x => x.Url));

        Assert.Empty(Run(Script, http, Values((Key, "9999999999")), cache));
        Assert.Equal(4, http.Requests.Count);
    }

    [Fact]
    public void DeletedEntity_ReturnsNoResultWithoutTryingTheOtherRegister()
    {
        // OdpisAktualny answers 204 No Content for an entity that has been deleted from the register
        var http = new FakeHttp(_ => Respond("NoContent", ""));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "0000008016")), cache));
        Assert.Equal(UrlFor("0000008016", "P"), Assert.Single(http.Requests).Url);

        Assert.Empty(Run(Script, http, Values((Key, "0000008016")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("BadRequest", """{ "title": "Bad Request", "status": 400 }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("ServiceUnavailable", "<html>maintenance</html>")]
    [InlineData("OK", "not json")]
    [InlineData("OK", """{ "something": "else" }""")]
    public void ApiCannotAnswer_ReturnsNoResultWithoutTryingTheOtherRegister(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "0000028860")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same number calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "0000028860")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "0000028860"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Orlen));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "0000028860")), cache);
        var second = Run(Script, http, Values((Key, "KRS 28860")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
        Assert.Equal("2001-07-19", Assert.Single(second).Data["krs.registrationDate"]);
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
