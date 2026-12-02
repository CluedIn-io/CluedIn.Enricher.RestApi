using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the VKBO (Belgium, Flanders) sample Process Script (docs/samples/vkbo-belgium) the same way
/// the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class VkboProcessScriptTests
{
    private const string Key = "organization.enterpriseNumber";
    private const string ItemsUrl = "https://geo.api.vlaanderen.be/VKBO/ogc/features/v1/collections/Vkbo/items";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.vkbo-process-script.js");

    private static string UrlFor(string enterpriseNumber)
        => $"{ItemsUrl}?f=application%2Fgeo%2Bjson&limit=5&filter-lang=cql-text&filter=Ondernemingsnr%3D%27{enterpriseNumber}%27";

    // A real response for 0400378485 (links left out)
    private const string Colruyt = """
        {
          "type": "FeatureCollection",
          "features": [{
            "type": "Feature",
            "id": "Vkbo.12141767",
            "geometry": { "type": "Point", "coordinates": [4.2210509, 50.7298409] },
            "properties": {
              "UIDN": 12141767, "OIDN": 7432171, "Ondernemingsnr": "0400378485", "Maatschappelijke_naam": "Colruyt Group",
              "Commerciele_naam": " ", "Afgekorte_naam": " ", "Zoeknaam": "COLRUYT GROUP",
              "Datum_inschrijving": "2003-01-18T00:00:00Z", "Startdatum": "1950-03-09T00:00:00Z", "Datum_stopzetting": "1900-01-01T00:00:00Z",
              "Reden_stopzetting": " ", "Datum_afsluiting": "9999-12-31T00:00:00Z", "Type_onderneming": "Rechtspersoon",
              "Ondernemingsnr_maatsch_zetel": " ", "Rechtsvorm": "Naamloze vennootschap", "Rechtstoestand": "Normale toestand",
              "KBO_Straat": "Edingensesteenweg", "KBO_Huisnr": "196", "KBO_Busnr": null, "KBO_NISCODE": "23027", "KBO_Postcode": "1500", "KBO_Gemeente": "Halle",
              "Telefoonnummer": " ", "Email": " ",
              "NACE_hoofdact_BTW": "47110", "NACE_versie_BTW": "2025", "Omschrijving_hoofdact_BTW": "Niet-gespecialiseerde detailhandel waarbij voedings- en genotmiddelen overheersen", "Aantal_hoofdact_BTW": 1,
              "NACE_hoofdact_RSZ": "70100", "NACE_Versie_RSZ": "2025", "Omschrijving_hoofdact_RSZ": "Activiteiten van hoofdkantoren", "Aantal_Hoofdact_RSZ": 1,
              "Personeelsklasse": "1000 en meer", "JAARREK_URL_NBB": "https://consult.cbso.nbb.be/consult-enterprise/0400378485"
            }
          }],
          "numberReturned": 1
        }
        """;

    [Fact]
    public void FlemishEnterprise_ReturnsVkboProperties()
    {
        var http = new FakeHttp(_ => Ok(Colruyt));

        var results = Run(Script, http, Values((Key, "0400378485")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(UrlFor("0400378485"), request.Url);
        Assert.Equal("GET", request.Method);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["vkbo.enterpriseNumber"] = "0400378485",
            ["vkbo.name"] = "Colruyt Group",
            ["vkbo.enterpriseType"] = "Rechtspersoon",
            ["vkbo.legalForm"] = "Naamloze vennootschap",
            ["vkbo.legalSituation"] = "Normale toestand",
            ["vkbo.startDate"] = "1950-03-09",
            ["vkbo.address"] = "Edingensesteenweg 196, 1500 Halle",
            ["vkbo.postalCode"] = "1500",
            ["vkbo.municipality"] = "Halle",
            ["vkbo.nisCode"] = "23027",
            ["vkbo.latitude"] = 50.7298409.ToString(),
            ["vkbo.longitude"] = 4.2210509.ToString(),
            ["vkbo.mainActivityCode"] = "47110",
            ["vkbo.mainActivity"] = "Niet-gespecialiseerde detailhandel waarbij voedings- en genotmiddelen overheersen",
            ["vkbo.naceVersion"] = "2025",
            ["vkbo.employerActivityCode"] = "70100",
            ["vkbo.employerActivity"] = "Activiteiten van hoofdkantoren",
            ["vkbo.employeeClass"] = "1000 en meer",
            ["vkbo.annualAccountsUrl"] = "https://consult.cbso.nbb.be/consult-enterprise/0400378485",
        }, Stringify(result.Data));
        Assert.IsType<string>(result.Data["vkbo.startDate"]);
    }

    [Fact]
    public void BoxNumberEmailAndCommercialName_AreAdded()
    {
        var http = new FakeHttp(_ => Ok(Colruyt
            .Replace("\"KBO_Busnr\": null", "\"KBO_Busnr\": \"A002\"")
            .Replace("\"Email\": \" \"", "\"Email\": \"info@example.be\"")
            .Replace("\"Commerciele_naam\": \" \"", "\"Commerciele_naam\": \"Colruyt\"")));

        var data = Assert.Single(Run(Script, http, Values((Key, "0400378485")))).Data;

        Assert.Equal("Edingensesteenweg 196 bus A002, 1500 Halle", data["vkbo.address"]);
        Assert.Equal("info@example.be", data["vkbo.email"]);
        Assert.Equal("Colruyt", data["vkbo.commercialName"]);
    }

    [Theory]
    [InlineData("0400378485")]
    [InlineData("0400.378.485")]
    [InlineData("BE 0400 378 485")]
    [InlineData("be0400378485")]
    [InlineData("400378485")] // old 9-digit form
    public void NormalisesEnterpriseNumber(string enterpriseNumber)
    {
        var http = new FakeHttp(_ => Ok(Colruyt));

        Run(Script, http, Values((Key, enterpriseNumber)));

        Assert.Equal(UrlFor("0400378485"), Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("0400378486")] // wrong check digits
    [InlineData("2268824951")] // establishment unit number, not an enterprise number
    [InlineData("NL123456789B01")]
    [InlineData("0400378485' OR '1'='1")]
    public void NoValidEnterpriseNumber_ReturnsNoResultWithoutCallingTheApi(string enterpriseNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, enterpriseNumber)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    // Observed from the real API for a Brussels enterprise (0202239951)
    [InlineData("OK", """{ "type": "FeatureCollection", "features": [], "numberReturned": 0 }""")]
    // What an ignored filter would return: other enterprises' rows
    [InlineData("OK", """{ "type": "FeatureCollection", "features": [{ "properties": { "Ondernemingsnr": "0402757262", "Maatschappelijke_naam": "Talonform" } }, { "properties": { "Ondernemingsnr": "2268824951", "Maatschappelijke_naam": "Classic Car Restauration Andy" } }] }""")]
    // Observed from the real API for an unknown property in the filter
    [InlineData("BadRequest", """{ "type": "InvalidParameterValue", "title": "Illegal property name: Bogus for feature type Vkbo" }""")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", "not json")]
    public void NotInVkboOrApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "0202239951")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same number calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "0202239951")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "0400378485"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Colruyt));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "0400378485")), cache);
        var second = Run(Script, http, Values((Key, "BE 0400.378.485")), cache);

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
