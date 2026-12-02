using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Recherche d'entreprises (France) sample Process Script
/// (docs/samples/recherche-entreprises-france) the same way the V2 REST API enricher does, against
/// a fake <c>http</c> object instead of the real API.
/// </summary>
public class SireneProcessScriptTests
{
    private const string Key = "organization.siren";
    private const string Url = "https://recherche-entreprises.api.gouv.fr/search?q=542051180&page=1&per_page=5";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.sirene-process-script.js");

    // Shortened from a real response for 542051180
    private const string TotalEnergies = """
        {
          "results": [
            {
              "siren": "542051180",
              "nom_complet": "TOTALENERGIES SE (TOTALENERGIE SE)",
              "nom_raison_sociale": "TOTALENERGIES SE",
              "sigle": null,
              "nombre_etablissements": 17,
              "nombre_etablissements_ouverts": 4,
              "siege": {
                "activite_principale": "70.10Z",
                "adresse": "LA DEFENSE 6 2 PLACE JEAN MILLIER 92400 COURBEVOIE",
                "code_postal": "92400",
                "libelle_commune": "COURBEVOIE",
                "est_siege": true,
                "etat_administratif": "A",
                "siret": "54205118000066"
              },
              "activite_principale": "70.10Z",
              "categorie_entreprise": "GE",
              "date_creation": "1954-01-01",
              "date_fermeture": null,
              "date_mise_a_jour": "2026-12-01T08:43:12",
              "dirigeants": [ { "nom": "POUYANNE", "prenoms": "PATRICK", "qualite": "Président-directeur général", "type_dirigeant": "personne physique" } ],
              "etat_administratif": "A",
              "nature_juridique": "5800",
              "tranche_effectif_salarie": "51",
              "statut_diffusion": "O",
              "tva": [ "FR59542051180" ]
            }
          ],
          "total_results": 1,
          "page": 1,
          "per_page": 5,
          "total_pages": 1
        }
        """;

    private static readonly Dictionary<string, string> TotalEnergiesData = new()
    {
        ["sirene.siren"] = "542051180",
        ["sirene.name"] = "TOTALENERGIES SE",
        ["sirene.vatNumber"] = "FR59542051180",
        ["sirene.legalFormCode"] = "5800",
        ["sirene.activityCode"] = "70.10Z",
        ["sirene.companyCategory"] = "GE",
        ["sirene.employeeRange"] = "2000-4999",
        ["sirene.creationDate"] = "1954-01-01",
        ["sirene.status"] = "Active",
        ["sirene.headOfficeSiret"] = "54205118000066",
        ["sirene.headOfficeAddress"] = "LA DEFENSE 6 2 PLACE JEAN MILLIER 92400 COURBEVOIE",
        ["sirene.postalCode"] = "92400",
        ["sirene.city"] = "COURBEVOIE",
        ["sirene.openEstablishments"] = "4",
    };

    [Fact]
    public void RegisteredCompany_SearchesBySirenAndReturnsSireneProperties()
    {
        var http = new FakeHttp(_ => Ok(TotalEnergies));

        var results = Run(Script, http, Values((Key, "542051180")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url, request.Url);
        Assert.Equal("GET", request.Method);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(TotalEnergiesData, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["sirene.creationDate"]);
    }

    [Theory]
    [InlineData("542051180")]
    [InlineData("542 051 180")]
    [InlineData("542.051.180")]
    [InlineData("54205118000066")] // SIRET
    [InlineData("542 051 180 00066")]
    [InlineData("FR59542051180")] // VAT number
    [InlineData("fr 59 542 051 180")]
    public void NormalisesSiren(string siren)
    {
        var http = new FakeHttp(_ => Ok(TotalEnergies));

        Run(Script, http, Values((Key, siren)));

        Assert.Equal(Url, Assert.Single(http.Requests).Url);
    }

    [Fact]
    public void LaPoste_IsAcceptedDespiteFailingTheLuhnCheck()
    {
        var http = new FakeHttp(_ => Ok("""{ "results": [ { "siren": "356000000", "nom_raison_sociale": "LA POSTE", "etat_administratif": "A" } ] }"""));

        var result = Assert.Single(Run(Script, http, Values((Key, "356 000 000"))));

        Assert.Equal("https://recherche-entreprises.api.gouv.fr/search?q=356000000&page=1&per_page=5", Assert.Single(http.Requests).Url);
        Assert.Equal("LA POSTE", result.Data["sirene.name"]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("542051181")] // wrong check digit
    [InlineData("999999999")]
    [InlineData("1234567890")]
    [InlineData("542-051-18A")]
    [InlineData("DE123456789")]
    public void NoValidSiren_ReturnsNoResultWithoutCallingTheApi(string siren)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, siren)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public void ProtectedValuesAndUnknownDates_AreLeftOut()
    {
        // Shortened from a real response for 552120222, whose head office address is protected
        var http = new FakeHttp(_ => Ok("""
            {
              "results": [
                {
                  "siren": "552120222",
                  "nom_complet": "SOCIETE GENERALE (SG)",
                  "nom_raison_sociale": "SOCIETE GENERALE",
                  "sigle": "SG",
                  "nombre_etablissements_ouverts": 2292,
                  "siege": { "adresse": "[PROTÉGÉ]", "code_postal": "[PROTÉGÉ]", "libelle_commune": "PARIS", "siret": "55212022200013" },
                  "activite_principale": "64.19Z",
                  "categorie_entreprise": "GE",
                  "date_creation": "1900-01-01",
                  "etat_administratif": "A",
                  "nature_juridique": "5599",
                  "tranche_effectif_salarie": "53",
                  "tva": [ "FR27552120222" ]
                }
              ]
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "552120222"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["sirene.siren"] = "552120222",
            ["sirene.name"] = "SOCIETE GENERALE",
            ["sirene.acronym"] = "SG",
            ["sirene.vatNumber"] = "FR27552120222",
            ["sirene.legalFormCode"] = "5599",
            ["sirene.activityCode"] = "64.19Z",
            ["sirene.companyCategory"] = "GE",
            ["sirene.employeeRange"] = "10000+",
            ["sirene.status"] = "Active",
            ["sirene.headOfficeSiret"] = "55212022200013",
            ["sirene.city"] = "PARIS",
            ["sirene.openEstablishments"] = "2292",
        }, Stringify(result.Data));
    }

    [Fact]
    public void CeasedCompany_StoresStatusAndClosureDate()
    {
        // Shortened from a real response for 665580148
        var http = new FakeHttp(_ => Ok("""
            {
              "results": [
                {
                  "siren": "665580148",
                  "nom_complet": "TOTAL",
                  "nom_raison_sociale": "TOTAL",
                  "nombre_etablissements_ouverts": 0,
                  "siege": { "adresse": "PL DE LA RESISTANCE 49400 SAUMUR", "code_postal": "49400", "libelle_commune": "SAUMUR", "siret": "66558014800013" },
                  "activite_principale": "81.21",
                  "date_creation": null,
                  "date_fermeture": "1984-12-25",
                  "etat_administratif": "C",
                  "nature_juridique": "5599",
                  "tranche_effectif_salarie": "NN",
                  "tva": null
                }
              ]
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "665580148"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["sirene.siren"] = "665580148",
            ["sirene.name"] = "TOTAL",
            ["sirene.legalFormCode"] = "5599",
            ["sirene.activityCode"] = "81.21",
            ["sirene.closureDate"] = "1984-12-25",
            ["sirene.status"] = "Ceased",
            ["sirene.headOfficeSiret"] = "66558014800013",
            ["sirene.headOfficeAddress"] = "PL DE LA RESISTANCE 49400 SAUMUR",
            ["sirene.postalCode"] = "49400",
            ["sirene.city"] = "SAUMUR",
            ["sirene.openEstablishments"] = "0",
        }, Stringify(result.Data));
    }

    [Fact]
    public void SearchMatchesOtherCompaniesFirst_UsesTheExactSirenMatch()
    {
        var http = new FakeHttp(_ => Ok("""
            {
              "results": [
                { "siren": "111111118", "nom_raison_sociale": "OTHER COMPANY" },
                { "siren": "542051180", "nom_raison_sociale": "TOTALENERGIES SE" }
              ]
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "542051180"))));

        Assert.Equal("TOTALENERGIES SE", result.Data["sirene.name"]);
    }

    [Theory]
    [InlineData("OK", """{ "results": [], "total_results": 0 }""")]
    [InlineData("OK", """{ "results": [ { "siren": "111111118", "nom_raison_sociale": "OTHER COMPANY" } ] }""")]
    [InlineData("OK", """{ "results": [ { "siren": "542051180", "nom_complet": null, "nom_raison_sociale": null } ] }""")]
    [InlineData("BadRequest", """{ "erreur": "Veuillez indiquer au moins un paramètre de recherche." }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("ServiceUnavailable", "<html>maintenance</html>")]
    [InlineData("OK", "not json")]
    public void ApiCannotAnswer_ReturnsNoResult(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "542051180")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same number calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "542051180")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "542051180"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameSirenAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(TotalEnergies));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "542051180")), cache);
        var second = Run(Script, http, Values((Key, "54205118000066")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(TotalEnergiesData, Stringify(Assert.Single(first).Data));
        Assert.Equal(TotalEnergiesData, Stringify(Assert.Single(second).Data));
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
