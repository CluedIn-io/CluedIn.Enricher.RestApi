using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the ANAF (Romania) sample Process Script (docs/samples/anaf-romania) the same way the V2
/// REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class AnafProcessScriptTests
{
    private const string Key = "organization.cui";
    private const string Url = "https://webservicesp.anaf.ro/api/PlatitorTvaRest/v9/tva";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.anaf-process-script.js");

    // A real response for 14399840 (the address_domiciliu_fiscal block is left out)
    private const string Dante = """
        {
          "found": [{
            "date_generale": {
              "data": "2026-12-02", "cui": 14399840, "denumire": "DANTE INTERNATIONAL SA",
              "adresa": "MUNICIPIUL BUCUREŞTI, SECTOR 2, STR. GARA HERĂSTRĂU, NR.6, CLADIREA GLOBALWORTH SQUARE, ET.1,2,3,5,8",
              "telefon": "", "fax": "", "codPostal": "", "act": "",
              "stare_inregistrare": "INREGISTRAT din data 29.08.2006",
              "data_inreg_Reg_RO_e_Factura": "",
              "organFiscalCompetent": "Direcţia Generală de Administrare a Marilor Contribuabili",
              "forma_de_proprietate": "PROPR.PRIVATA-CAPITAL PRIVAT AUTOHTON SI STRAIN",
              "forma_organizare": "PERSOANA JURIDICA",
              "forma_juridica": "SOCIETATE COMERCIALĂ PE ACŢIUNI",
              "data_inregistrare": "2002-01-23", "statusRO_e_Factura": false,
              "nrRegCom": "J2002000372404", "cod_CAEN": "4754", "iban": ""
            },
            "inregistrare_scop_Tva": { "scpTVA": true, "perioade_TVA": [{ "data_inceput_ScpTVA": "2002-02-01", "data_sfarsit_ScpTVA": "", "data_anul_imp_ScpTVA": "", "mesaj_ScpTVA": "" }] },
            "inregistrare_RTVAI": { "dataActualizareTvaInc": "", "dataPublicareTvaInc": "", "dataInceputTvaInc": "", "dataSfarsitTvaInc": "", "tipActTvaInc": "", "statusTvaIncasare": false },
            "stare_inactiv": { "dataInactivare": "", "dataReactivare": "", "dataPublicare": "", "dataRadiere": "", "statusInactivi": false },
            "inregistrare_SplitTVA": { "statusSplitTVA": false, "dataInceputSplitTVA": "", "dataAnulareSplitTVA": "" },
            "adresa_sediu_social": {
              "sdenumire_Localitate": "Sector 6 Mun. Bucureşti", "sdenumire_Judet": "MUNICIPIUL BUCUREŞTI", "scod_Judet": "40", "scod_JudetAuto": "B",
              "sdetalii_Adresa": "spatiul E47", "scod_Postal": "60787", "sdenumire_Strada": "Şos. Virtuţii", "snumar_Strada": "148", "scod_Localitate": "6", "stara": ""
            }
          }],
          "notFound": []
        }
        """;

    [Fact]
    public void RegisteredTaxpayer_PostsCuiAndDateAndReturnsAnafProperties()
    {
        var http = new FakeHttp(_ => Ok(Dante));

        var results = Run(Script, http, Values((Key, "14399840")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url, request.Url);
        Assert.Equal("POST", request.Method);
        Assert.Equal("application/json", request.Header("Content-Type"));
        var query = Assert.Single(request.Body);
        Assert.Equal(14399840, (long)query["cui"]);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", (string)query["data"]);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["anaf.cui"] = "14399840",
            ["anaf.name"] = "DANTE INTERNATIONAL SA",
            ["anaf.tradeRegisterNumber"] = "J2002000372404",
            ["anaf.registrationDate"] = "2002-01-23",
            ["anaf.registrationStatus"] = "INREGISTRAT",
            ["anaf.registrationStatusDate"] = "2006-08-29",
            ["anaf.legalForm"] = "SOCIETATE COMERCIALĂ PE ACŢIUNI",
            ["anaf.organizationForm"] = "PERSOANA JURIDICA",
            ["anaf.ownershipForm"] = "PROPR.PRIVATA-CAPITAL PRIVAT AUTOHTON SI STRAIN",
            ["anaf.caenCode"] = "4754",
            ["anaf.address"] = "MUNICIPIUL BUCUREŞTI, SECTOR 2, STR. GARA HERĂSTRĂU, NR.6, CLADIREA GLOBALWORTH SQUARE, ET.1,2,3,5,8",
            ["anaf.registeredOfficeAddress"] = "Şos. Virtuţii 148, spatiul E47, 060787, Sector 6 Mun. Bucureşti, MUNICIPIUL BUCUREŞTI",
            ["anaf.city"] = "Sector 6 Mun. Bucureşti",
            ["anaf.county"] = "MUNICIPIUL BUCUREŞTI",
            ["anaf.taxOffice"] = "Direcţia Generală de Administrare a Marilor Contribuabili",
            ["anaf.vatRegistered"] = "True",
            ["anaf.vatNumber"] = "RO14399840",
            ["anaf.vatCashAccounting"] = "False",
            ["anaf.splitVat"] = "False",
            ["anaf.eInvoiceRegistered"] = "False",
            ["anaf.inactive"] = "False",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["anaf.registrationDate"]);
    }

    [Fact]
    public void StruckOffInactiveTaxpayer_StoresStatusAndDates()
    {
        // Based on a real response for 18757763
        var http = new FakeHttp(_ => Ok("""
            {
              "found": [{
                "date_generale": { "cui": 18757763, "denumire": "MIT 2007 SRL", "stare_inregistrare": "RADIERE din data 15.07.2021", "nrRegCom": "J22/1440/2006", "cod_CAEN": "610", "data_inregistrare": "2006-06-13", "codPostal": "", "telefon": "" },
                "inregistrare_scop_Tva": { "scpTVA": false, "perioade_TVA": [] },
                "stare_inactiv": { "dataInactivare": "2019-02-08", "dataReactivare": "", "dataPublicare": "", "dataRadiere": "2021-07-15", "statusInactivi": true }
              }],
              "notFound": []
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "18757763"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["anaf.cui"] = "18757763",
            ["anaf.name"] = "MIT 2007 SRL",
            ["anaf.tradeRegisterNumber"] = "J22/1440/2006",
            ["anaf.registrationDate"] = "2006-06-13",
            ["anaf.registrationStatus"] = "RADIERE",
            ["anaf.registrationStatusDate"] = "2021-07-15",
            ["anaf.caenCode"] = "0610",
            ["anaf.vatRegistered"] = "False",
            ["anaf.inactive"] = "True",
            ["anaf.inactiveDate"] = "2019-02-08",
            ["anaf.deregistrationDate"] = "2021-07-15",
        }, Stringify(result.Data));
    }

    [Theory]
    [InlineData("14399840", 14399840)]
    [InlineData("RO14399840", 14399840)]
    [InlineData("ro 14 399 840", 14399840)]
    [InlineData("RO-14399840", 14399840)]
    [InlineData("0014399840", 14399840)]
    [InlineData("361757", 361757)]
    public void NormalisesCui(string cui, long expected)
    {
        var http = new FakeHttp(_ => Respond("NotFound", """{ "found": [], "notFound": [1] }"""));

        Run(Script, http, Values((Key, cui)));

        Assert.Equal(expected, (long)Assert.Single(Assert.Single(http.Requests).Body)["cui"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("14399841")] // wrong check digit
    [InlineData("12345678901")] // too long
    [InlineData("BG123456789")]
    [InlineData("abc")]
    public void NoValidCui_ReturnsNoResultWithoutCallingTheApi(string cui)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, cui)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    // Observed from the real API: not found, a rejected body, and the firewall's HTML page
    [InlineData("NotFound", """{ "found": [], "notFound": [14399840] }""")]
    [InlineData("BadRequest", """{ "timestamp": 1796190780411, "status": 400, "error": "Bad Request", "path": "/PlatitorTvaRest/v9/tva" }""")]
    [InlineData("OK", "<html><head><title>Request Rejected</title></head><body>The requested URL was rejected.</body></html>")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", """{ "found": [{ "date_generale": { "cui": 1590082, "denumire": "OMV PETROM SA" } }], "notFound": [] }""")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "14399840")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same CUI calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "14399840")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "14399840"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameCuiAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Dante));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "14399840")), cache);
        var second = Run(Script, http, Values((Key, "RO14399840")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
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
