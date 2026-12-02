using System;
using System.Collections.Generic;
using System.Linq;
using Jint.Runtime;
using Newtonsoft.Json.Linq;
using Xunit;
using static CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples.SampleScriptRunner;

namespace CluedIn.ExternalSearch.Providers.RestApi.Integration.Tests.Samples;

/// <summary>
/// Runs the Mongolian State Registration sample Process Script (docs/samples/burtgel-mongolia) the
/// same way the V2 REST API enricher does, against a fake <c>http</c> object instead of the real API.
/// </summary>
public class BurtgelProcessScriptTests
{
    private const string Key = "organization.mongoliaRegisterNumber";
    private const string Url = "https://opendata.burtgel.gov.mn/api/v1/entity?id=";

    // Embedded from docs/samples by the test project, so the tests always run the published sample
    private static readonly string Script = ReadEmbeddedScript("Samples.burtgel-process-script.js");

    // A real response for 2613247 (MIAT), with only three of its relationships
    private const string Miat = """
        {
          "entity": {
            "recordId": "mn-le-2613247",
            "statementId": "75d55d2abd26d2e88ed3b9b5853ae5f8e57548d4ff443164ede461f0c24caee5",
            "statementDate": "2026-12-02",
            "recordStatus": "new",
            "entityType": "registeredEntity",
            "entityTypeDetails": "ТӨХК",
            "name": "МИАТ",
            "jurisdictionName": "Mongolia",
            "jurisdictionCode": "MN",
            "registerNumber": "2613247",
            "stateRegNumber": "9012001007",
            "foundingDate": "2005-11-03",
            "registeredAddress": "Улаанбаатар, Хан-Уул, 21-р хороо, Буянт-Ухаа 45, өөрийн байр",
            "status": "Хэвийн",
            "registryUnit": "Улаанбаатар",
            "profitType": "Ашгийн төлөө",
            "companyTypeName": "ТӨХК",
            "companyTypeFullName": "Төрийн өмчит хувьцаат компани",
            "ownershipType": "Төрийн өмчийн",
            "founderCount": 1
          },
          "identifiers": [
            {
              "id": "2613247",
              "schemeName": "Хуулийн этгээдийн регистрийн дугаар (MN)"
            },
            {
              "id": "9012001007",
              "schemeName": "Улсын бүртгэлийн дугаар (MN)"
            }
          ],
          "addresses": [
            {
              "status": "Идэвхтэй",
              "addressType": "Байр хороолол",
              "city": "Улаанбаатар",
              "district": "Хан-Уул",
              "khoroo": "21-р хороо",
              "door": "Буянт-Ухаа 45, өөрийн байр",
              "fullAddress": "Улаанбаатар, Хан-Уул, 21-р хороо, Буянт-Ухаа 45, өөрийн байр",
              "registeredDate": "2005-11-03"
            }
          ],
          "activities": [
            {
              "status": "Идэвхтэй",
              "code": "5110",
              "name": "Иргэний нисэхийн үйл ажиллагаа",
              "licenseOrg": "Иргэний нисэхийн ерөнхий газар",
              "licenseNumber": "АТ-003",
              "startDate": "2004-11-01",
              "registeredDate": "2005-11-03"
            }
          ],
          "branches": [],
          "bans": [],
          "reorganisations": [],
          "closures": [],
          "deregistrations": [],
          "relationships": [
            {
              "recordId": "mn-rel-2a897086cb28d18f55bd5534d69dd109ba23bd07",
              "recordStatus": "new",
              "interestedParty": "mn-person-d25e63b51570884f025fd80f11abb9caa5979284991103a23416334b6ee26ef9",
              "role": "executive",
              "roleName": "Гүйцэтгэх удирдлага",
              "category": "Иргэн",
              "status": "Идэвхтэй",
              "positionName": "Гүйцэтгэх захирал",
              "partyName": "Тунсаг Тэлмэн",
              "partyType": "person",
              "interests": [
                {
                  "idx": 1,
                  "type": "seniorManagingOfficial",
                  "beneficialOwnershipOrControl": false,
                  "details": "Гүйцэтгэх захирал",
                  "startDate": "2026-02-13"
                }
              ]
            },
            {
              "recordId": "mn-rel-8b61b2422b522b5cdda1dd47fba7277eb16589ec",
              "recordStatus": "closed",
              "interestedParty": "mn-person-dda95a7c873f6287b96b5a82dfaab441f8878be18c8bbbb61c06af736b7eaebb",
              "role": "executive",
              "roleName": "Гүйцэтгэх удирдлага",
              "category": "Иргэн",
              "status": "Идэвхгүй",
              "positionName": "Гүйцэтгэх захирлын үүргийг түр орлон гүйцэтгэгч",
              "partyName": "Батбаяр Мөнхтамир",
              "partyType": "person",
              "interests": [
                {
                  "idx": 1,
                  "type": "seniorManagingOfficial",
                  "beneficialOwnershipOrControl": false,
                  "details": "Гүйцэтгэх захирлын үүргийг түр орлон гүйцэтгэгч",
                  "startDate": "2021-10-08",
                  "endDate": "2021-11-08"
                }
              ]
            },
            {
              "recordId": "mn-rel-1d383680a0db438f24d8cc3effe3722ac873ef06",
              "recordStatus": "new",
              "interestedParty": "mn-le-6098169",
              "role": "founder",
              "roleName": "Үүсгэн байгуулагч",
              "category": "Хуулийн этгээд",
              "status": "Идэвхтэй",
              "partyName": "Төрийн өмчийн бодлого, зохицуулалтын газар",
              "partyType": "entity",
              "partyRegisterNumber": "6098169",
              "interests": [
                {
                  "idx": 1,
                  "type": "shareholding",
                  "directOrIndirect": "direct",
                  "beneficialOwnershipOrControl": false,
                  "details": "Үүсгэн байгуулагч",
                  "startDate": "2005-11-03"
                }
              ]
            }
          ],
          "holdings": [],
          "holdingsTotal": 0
        }
        """;

    // A dissolved entity: the fields of a real response for 3250911 that the script reads
    private const string Dissolved = """
        {
          "entity": {
            "recordId": "mn-le-3250911", "recordStatus": "closed", "entityType": "registeredEntity", "name": "Аав алтай",
            "registerNumber": "3250911", "stateRegNumber": "0520001027", "foundingDate": "2015-12-31", "dissolutionDate": "2021-11-03",
            "registeredAddress": "Говь-Алтай, Есөнбулаг, 4-р баг, Харзат, 14-р гудамж 28 байр 1 тоот", "status": "Татан буугдсан",
            "registryUnit": "Говь-Алтай", "profitType": "Ашгийн төлөө", "companyTypeName": "Нөхөрлөл /ББН/",
            "companyTypeFullName": "Нөхөрлөл /ББН/", "ownershipType": "Хувийн", "founderCount": 3
          },
          "activities": [],
          "relationships": [],
          "closures": [{ "entityName": "Өөрийн хүсэлтээр", "decisionDate": "2021-11-03", "decisionNumber": "01", "registeredDate": "2022-07-22" }],
          "deregistrations": [{ "status": "Татан буугдсан", "number": "01", "date": "2021-11-03" }]
        }
        """;

    [Fact]
    public void RegisteredEntity_GetsEntityAndReturnsMnregisterProperties()
    {
        var http = new FakeHttp(_ => Ok(Miat));

        var results = Run(Script, http, Values((Key, "2613247")));

        var request = Assert.Single(http.Requests);
        Assert.Equal(Url + "2613247", request.Url);
        Assert.Equal("GET", request.Method);
        // No API key: no X-Api-Key header
        Assert.Null(request.Header("X-Api-Key"));

        var result = Assert.Single(results);
        Assert.Equal(100, result.Score);
        Assert.Equal(new Dictionary<string, string>
        {
            ["mnregister.registerNumber"] = "2613247",
            ["mnregister.stateRegistrationNumber"] = "9012001007",
            ["mnregister.name"] = "МИАТ",
            ["mnregister.legalForm"] = "Төрийн өмчит хувьцаат компани",
            ["mnregister.legalFormCode"] = "ТӨХК",
            ["mnregister.status"] = "Хэвийн",
            ["mnregister.foundingDate"] = "2005-11-03",
            ["mnregister.address"] = "Улаанбаатар, Хан-Уул, 21-р хороо, Буянт-Ухаа 45, өөрийн байр",
            ["mnregister.registryUnit"] = "Улаанбаатар",
            ["mnregister.profitType"] = "Ашгийн төлөө",
            ["mnregister.ownershipType"] = "Төрийн өмчийн",
            ["mnregister.founderCount"] = "1",
            ["mnregister.executive"] = "Тунсаг Тэлмэн",
            ["mnregister.executivePosition"] = "Гүйцэтгэх захирал",
            ["mnregister.activityCodes"] = "5110",
        }, Stringify(result.Data));
        // Kept as text, not turned into a DateTime by the enricher's JSON deserialisation
        Assert.IsType<string>(result.Data["mnregister.foundingDate"]);
    }

    [Fact]
    public void DissolvedEntity_StoresStatusAndDissolutionDateAndLeavesOutEmptyValues()
    {
        var http = new FakeHttp(_ => Ok(Dissolved));

        var result = Assert.Single(Run(Script, http, Values((Key, "3250911"))));

        Assert.Equal("Татан буугдсан", result.Data["mnregister.status"].ToString());
        Assert.Equal("2021-11-03", result.Data["mnregister.dissolutionDate"].ToString());
        Assert.False(result.Data.ContainsKey("mnregister.executive"));
        Assert.False(result.Data.ContainsKey("mnregister.activityCodes"));
    }

    [Fact]
    public void InactiveExecutivesAndActivities_AreSkippedAndCodesAreListedOnce()
    {
        var body = JObject.Parse(Miat);
        var relationships = (JArray)body["relationships"];
        var current = relationships[0];
        current.Remove();
        relationships.Add(current);
        body["activities"] = JArray.Parse("""
            [
              { "status": "Идэвхтэй", "code": "1050", "name": "A" },
              { "status": "Идэвхгүй", "code": "9999", "name": "B" },
              { "status": "Идэвхтэй", "code": "1101", "name": "C" },
              { "status": "Идэвхтэй", "code": "1050", "name": "D" }
            ]
            """);
        var http = new FakeHttp(_ => Ok(body.ToString()));

        var result = Assert.Single(Run(Script, http, Values((Key, "2613247"))));

        Assert.Equal("Тунсаг Тэлмэн", result.Data["mnregister.executive"].ToString());
        Assert.Equal("1050; 1101", result.Data["mnregister.activityCodes"].ToString());
    }

    [Fact]
    public void LargeEntity_StaysWithinTheStatementLimit()
    {
        // Listed companies can have thousands of shareholders. The script reads at most
        // MAX_LIST_ITEMS items of each list, so it stays within MaxStatements(10_000).
        var body = JObject.Parse(Miat);
        var executive = body["relationships"][0];
        var shareholders = Enumerable.Range(0, 20_000).Select(i => new JObject
        {
            ["role"] = "shareholderOrMember",
            ["status"] = "Идэвхтэй",
            ["partyName"] = $"Shareholder {i}",
            ["interests"] = new JArray(new JObject { ["type"] = "shareholding" }),
        });
        body["relationships"] = new JArray(shareholders.Append(executive));
        body["activities"] = new JArray(Enumerable.Range(0, 20_000).Select(i => new JObject { ["status"] = "Идэвхтэй", ["code"] = (1000 + i).ToString() }));
        var http = new FakeHttp(_ => Ok(body.ToString()));

        var result = Assert.Single(Run(Script, http, Values((Key, "2613247"))));

        Assert.Equal("МИАТ", result.Data["mnregister.name"].ToString());
        Assert.False(result.Data.ContainsKey("mnregister.executive"));
        Assert.Equal(100, result.Data["mnregister.activityCodes"].ToString().Split("; ").Length);
    }

    [Fact]
    public void ApiKey_IsSentInXApiKeyHeader()
    {
        var http = new FakeHttp(_ => Ok(Miat));

        Assert.Single(Run(Script, http, Values((Key, "2613247")), apiKey: "od_test"));

        Assert.Equal("od_test", Assert.Single(http.Requests).Header("X-Api-Key"));
    }

    [Theory]
    [InlineData("2613247")]
    [InlineData("261 3247")]
    [InlineData("261-3247")]
    [InlineData("mn-le-2613247")]
    [InlineData("MN-LE-2613247")]
    public void NormalisesRegisterNumber(string registerNumber)
    {
        var http = new FakeHttp(_ => Ok(Miat));

        Assert.Single(Run(Script, http, Values((Key, registerNumber))));

        Assert.Equal(Url + "2613247", Assert.Single(http.Requests).Url);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("261324")] // 6 digits
    [InlineData("26132471")] // 8 digits
    [InlineData("9012001007")] // state registration number, not the register number
    [InlineData("АБ12345678")] // a person's register number
    [InlineData("abc")]
    public void NoValidRegisterNumber_ReturnsNoResultWithoutCallingTheApi(string registerNumber)
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Empty(Run(Script, http, Values((Key, registerNumber))));
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("NotFound", """{"error":"not_found"}""")]
    [InlineData("BadRequest", "")]
    [InlineData("OK", "{}")]
    [InlineData("InternalServerError", "")]
    [InlineData("OK", "not json")]
    public void ApiHasNoAnswer_ReturnsNoResultAndIsNotCached(string httpStatus, string content)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));
        var cache = new FakeCache();

        Assert.Empty(Run(Script, http, Values((Key, "9999999")), cache));
        Assert.Empty(Run(Script, http, Values((Key, "9999999")), cache));
        Assert.Equal(2, http.Requests.Count);
    }

    [Theory]
    [InlineData("Unauthorized", """{"error":"invalid_api_key","message":"API түлхүүр буруу эсвэл хүчингүй болсон байна."}""", "API key")]
    [InlineData("Forbidden", "", "API key")]
    [InlineData("PaymentRequired", "", "active plan")]
    public void ApiKeyRejectedOrNeeded_ThrowsErrorThatIsNotRetried(string httpStatus, string content, string message)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, content));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "2613247")), apiKey: "od_wrong"));

        Assert.Contains(message, ex.Message);
        Assert.DoesNotContain("TooManyRequests", ex.ToString());
    }

    [Theory]
    [InlineData("TooManyRequests")]
    [InlineData("ServiceUnavailable")]
    public void ApiBusy_ThrowsErrorTheEnricherRetries(string httpStatus)
    {
        var http = new FakeHttp(_ => Respond(httpStatus, ""));

        var ex = Assert.Throws<JavaScriptException>(() => Run(Script, http, Values((Key, "2613247"))));

        // RestApiExternalSearchProvider.ExecuteSearch retries when the exception text contains "TooManyRequests"
        Assert.Contains("TooManyRequests", ex.ToString());
    }

    [Fact]
    public void SameNumberAgain_UsesCachedAnswer()
    {
        var http = new FakeHttp(_ => Ok(Miat));
        var cache = new FakeCache();

        var first = Run(Script, http, Values((Key, "2613247")), cache);
        var second = Run(Script, http, Values((Key, "mn-le-2613247")), cache);

        Assert.Single(http.Requests);
        Assert.Equal(Stringify(Assert.Single(first).Data), Stringify(Assert.Single(second).Data));
    }

    [Fact]
    public void TestConnection_PassesWithPlaceholderValuesWithoutCallingTheApi()
    {
        var http = FakeHttp.MustNotBeCalled();

        Assert.Equal("[]", TestConnection(Script, http, [Key]));
        Assert.Empty(http.Requests);
    }
}
