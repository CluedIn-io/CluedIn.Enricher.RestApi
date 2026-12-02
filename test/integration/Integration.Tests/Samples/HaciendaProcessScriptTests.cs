using System.Collections.Generic;
using Jint.Runtime;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Ministerio de Hacienda (Costa Rica) sample Process Script (docs/samples/hacienda-costa-rica)
/// the same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class HaciendaProcessScriptTests
{
    private const string Key = "organization.cedulaJuridica";
    private const string Url = "https://api.hacienda.go.cr/fe/ae?identificacion=";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.hacienda-process-script.js");

    // Shortened from a real response for 3101005744
    private const string PurdyMotor = """
        {
          "nombre": "PURDY MOTOR SOCIEDAD ANONIMA",
          "tipoIdentificacion": "02",
          "regimen": { "codigo": 1, "descripcion": "Régimen general" },
          "situacion": { "moroso": "NO", "omiso": "NO", "estado": "Inscrito", "administracionTributaria": "Dirección de Grandes Contribuyentes Nacionales" },
          "actividades": [
            { "estado": "A", "tipo": "S", "codigo": "4774.0", "descripcion": "Venta al por menor de artículos de segunda mano" },
            { "estado": "A", "tipo": "P", "codigo": "4520.0", "descripcion": "Mantenimiento y reparación de vehículos automotores" },
            { "estado": "I", "tipo": "S", "codigo": "9999.0", "descripcion": "Inactive activity" },
            { "estado": "A", "tipo": "S", "codigo": "7710.1", "descripcion": "Alquiler de automóviles sin conductor" }
          ]
        }
        """;

    [Fact]
    public void RegisteredTaxpayer_ReturnsHaciendaProperties()
    {
        var http = new FakeHttp(_ => Ok(PurdyMotor));

        var results = Run(Script, http, Values((Key, "3101005744")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "3101005744", request.Url);
        Assert.Equal("GET", request.Method);

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["hacienda.identification"] = "3101005744",
            ["hacienda.name"] = "PURDY MOTOR SOCIEDAD ANONIMA",
            ["hacienda.identificationType"] = "Cédula jurídica",
            ["hacienda.taxStatus"] = "Inscrito",
            ["hacienda.taxRegime"] = "Régimen general",
            ["hacienda.taxRegimeCode"] = "1",
            ["hacienda.delinquent"] = "False",
            ["hacienda.nonFiler"] = "False",
            ["hacienda.taxOffice"] = "Dirección de Grandes Contribuyentes Nacionales",
            ["hacienda.mainActivityCode"] = "4520.0",
            ["hacienda.mainActivity"] = "Mantenimiento y reparación de vehículos automotores",
            ["hacienda.activityCodes"] = "4774.0; 4520.0; 7710.1",
        }, Stringify(result.Data));
    }

    [Fact]
    public void DelinquentTaxpayerWithEmptyTaxOffice_IsHandled()
    {
        // From a real response for 3101500000 (the mensaje field isn't stored)
        var http = new FakeHttp(_ => Ok("""
            {
              "nombre": "EL CARRETON DE LOS COPOS SOCIEDAD ANONIMA",
              "tipoIdentificacion": "02",
              "regimen": { "codigo": 1, "descripcion": "Régimen General" },
              "situacion": { "moroso": "SI", "omiso": "SI", "estado": "Inscrito de Oficio", "administracionTributaria": "", "mensaje": "El emisor tiene condición diferente a “Inscrito”." },
              "actividades": [ { "estado": "A", "tipo": "P", "codigo": "960113", "descripcion": "PERSONA JURIDICA LEGALMENTE CONSTITUIDAS" } ]
            }
            """));

        var result = Assert.Single(Run(Script, http, Values((Key, "3101500000"))));

        Assert.Equal(new Dictionary<string, string>
        {
            ["hacienda.identification"] = "3101500000",
            ["hacienda.name"] = "EL CARRETON DE LOS COPOS SOCIEDAD ANONIMA",
            ["hacienda.identificationType"] = "Cédula jurídica",
            ["hacienda.taxStatus"] = "Inscrito de Oficio",
            ["hacienda.taxRegime"] = "Régimen General",
            ["hacienda.taxRegimeCode"] = "1",
            ["hacienda.delinquent"] = "True",
            ["hacienda.nonFiler"] = "True",
            ["hacienda.mainActivityCode"] = "960113",
            ["hacienda.mainActivity"] = "PERSONA JURIDICA LEGALMENTE CONSTITUIDAS",
            ["hacienda.activityCodes"] = "960113",
        }, Stringify(result.Data));
    }

    [Theory]
    [InlineData("3101005744")]
    [InlineData("3-101-005744")]
    [InlineData("3 101 005744")]
    [InlineData("3.101.005744")]
    public void NormalisesCedulaJuridica(string cedula)
    {
        var http = new FakeHttp(_ => Ok(PurdyMotor));

        Run(Script, http, Values((Key, cedula)));

        Assert.Equal(Url + "3101005744", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("112340567")] // 9 digits: a personal cédula física
    [InlineData("0101005744")] // starts with 0
    [InlineData("31010057441")]
    [InlineData("abc")]
    public void NoValidCedulaJuridica_ReturnsNoResultWithoutCallingTheApi(string cedula)
    {
        var http = FakeHttp.MustNotBeCalled();

        var results = Run(Script, http, Values((Key, cedula)));

        Assert.Empty(results);
        Assert.Empty(http.Requests);
    }

    [Theory]
    // Observed from the real API
    [InlineData("NotFound", """{ "code": 404, "status": "Information no available on this system, please try again with new values" }""")]
    [InlineData("BadRequest", "<html><body><h1>Estimado usuario</h1><p>Por este medio le informamos que el número de identificación utilizado no es válido.</p></body></html>")]
    [InlineData("Forbidden", "<html><body><h1>Estimado usuario</h1></body></html>")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", "not json")]
    [InlineData("OK", "{}")]
    public void ApiCannotAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "3101999999")), cache));
        Assert.Single(http.Requests);

        // Not cached: the next record with the same number calls the API again
        Assert.Empty(Run(Script, http, Values((Key, "3101999999")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public void ApiBusy_ThrowsErrorTheEnricherRetries()
    {
        var http = new FakeHttp(_ => Respond("TooManyRequests", ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "3101005744"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(PurdyMotor));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "3101005744")), cache);
        var second = Run(Script, http, Values((Key, "3-101-005744")), cache);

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
