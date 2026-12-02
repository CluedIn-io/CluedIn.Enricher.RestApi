using System;
using System.Collections.Generic;
using Jint.Runtime;
using Newtonsoft.Json.Linq;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the data.egov.kz legal entities sample Process Script (docs/samples/egov-kazakhstan) the
/// same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class EgovKzProcessScriptTests
{
    private const string Key = "organization.bin";
    private const string Url = "https://data.egov.kz/api/v4/gbd_ul/v1";
    private const string ApiKey = "test-api-key";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.egov-kz-process-script.js");

    // The two records the portal holds for 940140000385 (Halyk Bank), in the array form API
    // version 4 returns: an older load (date without a time zone, old name) and the current one
    private const string HalykBank = """
        [
          {
            "datereg": "1994-01-20",
            "addresskz": "A26M3K5, АЛМАТЫ ҚАЛАСЫ, МЕДЕУ АУДАНЫ, ДАҢҒЫЛЫ АЛЬ-ФАРАБИ, д. 40",
            "okedru": "ДЕЯТЕЛЬНОСТЬ СБЕРЕГАТЕЛЬНЫХ БАНКОВ",
            "namekz": "\"Қазақстан халық жинақ Банкі\" акционерлік қоғамы",
            "bin": "940140000385",
            "director": "ШАЯХМЕТОВА УМУТ БОЛАТХАНОВНА",
            "statusru": "Зарегистрирован",
            "nameru": "Акционерное общество \"Народный сберегательный банк Казахстана\"",
            "addressru": "A26M3K5, ГОРОД АЛМАТЫ, РАЙОН МЕДЕУСКИЙ, ПР. АЛЬ-ФАРАБИ, д. 40",
            "okedkz": "ЖИНАҚ БАНКІЛЕРІНІҢ ҚЫЗМЕТІ",
            "statuskz": "Тіркелді",
            "id": "7141272"
          },
          {
            "datereg": "1994-01-20+06:00",
            "addresskz": "A26M3K5, Алматы қаласы, Медеу ауданы, АЛЬ-ФАРАБИ даңғылы, 40 ү.",
            "okedru": "ДЕЯТЕЛЬНОСТЬ СБЕРЕГАТЕЛЬНЫХ БАНКОВ",
            "namekz": "\"Қазақстан Халық Банкі\" акционерлік қоғамы",
            "bin": "940140000385",
            "director": "ШАЯХМЕТОВА УМУТ БОЛАТХАНОВНА",
            "statusru": "Зарегистрирован",
            "nameru": "Акционерное общество \"Народный Банк Казахстана\"",
            "addressru": "A26M3K5, город Алматы, Медеуский район, пр. АЛЬ-ФАРАБИ, д. 40",
            "okedkz": "ЖИНАҚ БАНКІЛЕРІНІҢ ҚЫЗМЕТІ",
            "statuskz": "Тіркелді",
            "id": "7141272"
          }
        ]
        """;

    // A liquidated entity, with only one record
    private const string Liquidated = """
        [
          {
            "datereg": "2018-04-12+05:00",
            "addresskz": "100000, Қарағанды облысы, Шет ауданы, Ақсу-Аюлы ауылы, Жанқұтты би көшесі, 37 ү.",
            "okedru": "ДЕЯТЕЛЬНОСТЬ ЛОМБАРДОВ",
            "namekz": "\"PANA KZ Lombard\" жауапкершілігі шектеулі серіктестігі",
            "bin": "180440017350",
            "director": "БАЛАКАНОВА ЭЛЬМИРА САЯТОВНА",
            "statusru": "Ликвидирован",
            "nameru": "Товарищество с ограниченной ответственностью \"PANA KZ Lombard\"",
            "addressru": "100000, Карагандинская область, Шетский район, село Аксу-Аюлы, ул. Жангутты би, д. 37",
            "okedkz": "",
            "statuskz": "Таратылды",
            "id": "123885123"
          }
        ]
        """;

    private static JObject Source(SentRequest request)
        => JObject.Parse(System.Web.HttpUtility.ParseQueryString(new Uri(request.Url).Query)["source"]);

    [Fact]
    public void RegisteredEntity_QueriesByBinWithApiKeyAndPrefersTheCurrentRecord()
    {
        var http = new FakeHttp(_ => Ok(HalykBank));

        var results = Run(Script, http, Values((Key, "940140000385")), apiKey: ApiKey);

        var request = Assert.Single(http.Requests);
        Assert.Equal("GET", request.Method);
        var uri = new Uri(request.Url);
        Assert.Equal(Url, uri.GetLeftPart(UriPartial.Path));
        Assert.Equal(ApiKey, System.Web.HttpUtility.ParseQueryString(uri.Query)["apiKey"]);
        Assert.Equal("940140000385", (string)Source(request).SelectToken("query.bool.must[0].match.bin"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["kzegov.bin"] = "940140000385",
            ["kzegov.name"] = "Акционерное общество \"Народный Банк Казахстана\"",
            ["kzegov.nameKz"] = "\"Қазақстан Халық Банкі\" акционерлік қоғамы",
            ["kzegov.status"] = "Зарегистрирован",
            ["kzegov.statusKz"] = "Тіркелді",
            ["kzegov.registrationDate"] = "1994-01-20",
            ["kzegov.address"] = "A26M3K5, город Алматы, Медеуский район, пр. АЛЬ-ФАРАБИ, д. 40",
            ["kzegov.addressKz"] = "A26M3K5, Алматы қаласы, Медеу ауданы, АЛЬ-ФАРАБИ даңғылы, 40 ү.",
            ["kzegov.mainActivity"] = "ДЕЯТЕЛЬНОСТЬ СБЕРЕГАТЕЛЬНЫХ БАНКОВ",
            ["kzegov.mainActivityKz"] = "ЖИНАҚ БАНКІЛЕРІНІҢ ҚЫЗМЕТІ",
            ["kzegov.director"] = "ШАЯХМЕТОВА УМУТ БОЛАТХАНОВНА",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["kzegov.registrationDate"]);
    }

    [Fact]
    public void OnlyOlderRecord_IsUsed()
    {
        var older = JArray.Parse(HalykBank)[0].ToString();
        var http = new FakeHttp(_ => Ok($"[{older}]"));

        var result = Assert.Single(Run(Script, http, Values((Key, "940140000385")), apiKey: ApiKey));

        Assert.Equal("Акционерное общество \"Народный сберегательный банк Казахстана\"", result.Data["kzegov.name"].ToString());
        Assert.Equal("1994-01-20", result.Data["kzegov.registrationDate"].ToString());
    }

    [Fact]
    public void LiquidatedEntity_StoresStatusAndLeavesOutEmptyValues()
    {
        var http = new FakeHttp(_ => Ok(Liquidated));

        var result = Assert.Single(Run(Script, http, Values((Key, "180440017350")), apiKey: ApiKey));

        Assert.Equal("Ликвидирован", result.Data["kzegov.status"].ToString());
        Assert.Equal("2018-04-12", result.Data["kzegov.registrationDate"].ToString());
        Assert.False(result.Data.ContainsKey("kzegov.mainActivityKz"));
    }

    [Fact]
    public void WrappedResponse_IsAlsoRead()
    {
        var http = new FakeHttp(_ => Ok($$"""{ "totalCount": 1, "data": {{Liquidated}} }"""));

        var result = Assert.Single(Run(Script, http, Values((Key, "180440017350")), apiKey: ApiKey));

        Assert.Equal("180440017350", result.Data["kzegov.bin"].ToString());
    }

    [Theory]
    [InlineData("940140000385")]
    [InlineData("9401 4000 0385")]
    [InlineData("BIN 940140000385")]
    [InlineData("БИН 940140000385")]
    [InlineData("бсн940140000385")]
    [InlineData("940140-000385")]
    public void NormalisesBin(string bin)
    {
        var http = new FakeHttp(_ => Ok(HalykBank));

        Assert.Single(Run(Script, http, Values((Key, bin)), apiKey: ApiKey));

        Assert.Equal("940140000385", (string)Source(Assert.Single(http.Requests)).SelectToken("query.bool.must[0].match.bin"));
    }

    [Theory]
    [InlineData("990140000483")]
    [InlineData("261240900128")]
    [InlineData("000740001307")] // check digit from the second set of weights
    public void AcceptsValidBins(string bin)
    {
        var http = new FakeHttp(_ => Ok("[]"));

        Run(Script, http, Values((Key, bin)), apiKey: ApiKey);

        Assert.Single(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("940140000386")] // wrong check digit
    [InlineData("123456789012")] // wrong check digit
    [InlineData("94014000038")] // 11 digits
    [InlineData("9401400003850")] // 13 digits
    [InlineData("KZ940140000385")]
    public void NoValidBin_ReturnsNoResultWithoutCallingTheApi(string bin)
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Empty(Run(Script, http, Values((Key, bin)), apiKey: ApiKey));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void NoApiKey_ReturnsNoResultWithoutCallingTheApi(string apiKey)
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Empty(Run(Script, http, Values((Key, "940140000385")), apiKey: apiKey));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("OK", "[]")]
    [InlineData("OK", """[{ "bin": "940140000386", "nameru": "Other" }]""")]
    [InlineData("OK", """{ "totalCount": 0, "data": [] }""")]
    [InlineData("BadRequest", """{"error":"SearchPhaseExecutionException[...]"}""")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", "not json")]
    public void ApiHasNoAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "940140000385")), cache, ApiKey));
        Assert.Empty(Run(Script, http, Values((Key, "940140000385")), cache, ApiKey));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("Forbidden", """{"error":"API key is invalid","status":"403"}""")]
    [InlineData("Unauthorized", "")]
    public void ApiKeyRejected_ThrowsErrorThatIsNotRetried(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "940140000385")), apiKey: "wrong"));

        Assert.Contains("API key", ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("TooManyRequests")]
    [InlineData("ServiceUnavailable")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "940140000385")), apiKey: ApiKey));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameBinAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(HalykBank));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "940140000385")), cache, ApiKey);
        var second = Run(Script, http, Values((Key, "BIN 9401 4000 0385")), cache, ApiKey);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Equal("[]", TestConnection(Script, http, [Key], ApiKey));
        Assert.Empty(http.Requests);
    }
}
