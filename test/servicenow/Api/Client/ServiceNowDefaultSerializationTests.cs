// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.ServiceNow.Api.Client.TestFixtures;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Pins what a client registered without settings sends and reads for the types of the client itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowDefaultSerializationTests
{
	private const string CLIENT_NAME = "sn";
	private const string API_KEY = "sn-api";
	private const string IMPORT_KEY = "sn-import";

	private static ServiceProvider Build(ScriptedHttpMessageHandler handler)
		=> RetryTestHost.Build(CLIENT_NAME, handler, static services => services
			.AddServiceNowApiClient(API_KEY, CLIENT_NAME)
			.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME));

	private static Dictionary<string, object> Record() => new()
	{
		["Text"] = "x",
		["flag"] = true,
		["small"] = 2,
		["big"] = 5_000_000_000L,
		["ratio"] = 1.5,
		["price"] = 2.50m,
		["at"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		["id"] = new Guid("11111111-2222-3333-4444-555555555555"),
		["gone"] = null!,
		["nested"] = new Dictionary<string, object> { ["Inner"] = 1 },
		["words"] = new[] { "a", "b" },
		["mixed"] = new List<object> { 1, "two" },
		["choice"] = ServiceNowEnums.DisplayValuePreference.All,
		["node"] = new JsonObject { ["Kept"] = null },
	};

	private const string SENT = """{"Text":"x","flag":true,"small":2,"big":5000000000,"ratio":1.5,"price":2.50,"at":"2026-01-02T03:04:05Z","id":"11111111-2222-3333-4444-555555555555","gone":null,"nested":{"Inner":1},"words":["a","b"],"mixed":[1,"two"],"choice":"all","node":{"Kept":null}}""";

	private const string ANSWERED = """{"text":"x","flag":true,"off":false,"small":2,"ratio":1.5,"at":"2026-01-02T03:04:05Z","when":"2026-01-02 03:04:05","gone":null,"ref":{"value":"v"},"list":[1]}""";

	private static void AssertInferredValues(Dictionary<string, object> values)
	{
		Assert.Equal("x", Assert.IsType<string>(values["text"]));
		Assert.True(Assert.IsType<bool>(values["flag"]));
		Assert.False(Assert.IsType<bool>(values["off"]));
		Assert.Equal(2L, Assert.IsType<long>(values["small"]));
		Assert.Equal(1.5, Assert.IsType<double>(values["ratio"]));
		Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), Assert.IsType<DateTime>(values["at"]));
		Assert.Equal("2026-01-02 03:04:05", Assert.IsType<string>(values["when"]));
		Assert.Null(values["gone"]);
		Assert.Equal("v", Assert.IsType<JsonElement>(values["ref"]).GetProperty("value").GetString());
		Assert.Equal(JsonValueKind.Array, Assert.IsType<JsonElement>(values["list"]).ValueKind);
	}

	/// <summary>Verifies the body of a dictionary record and the values read back from a single legacy record.</summary>
	[Fact]
	public async Task LegacyCreate_SendsTheDictionaryAndReadsInferredValues()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json($$"""{"result":{{ANSWERED}},"Extra":1}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		using ApiResponse<ServiceNowTableRecordResult> response = await client.CreateRecordAsync("incident", Record(), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Null(response.Error);
		Assert.Equal(SENT, handler.Requests[0].Body);
		AssertInferredValues(response.Content!.Result);
	}

	/// <summary>Verifies a member of the response beside <c>result</c> is kept for a single record.</summary>
	[Fact]
	public async Task LegacyGetRecordById_KeepsAMemberBesideTheResult()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"result":{"sys_id":"a"},"session":{"id":"s1"}}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		using ApiResponse<ServiceNowTableRecordResult> response = await client.GetRecordByIdAsync("incident", "a", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Null(response.Error);
		Assert.Equal("a", response.Content!.Result["sys_id"]);
		KeyValuePair<string, JsonElement> extra = Assert.Single(response.Content.AdditionalProperties);
		Assert.Equal("session", extra.Key);
		Assert.Equal("s1", extra.Value.GetProperty("id").GetString());
	}

	/// <summary>Verifies a member of the response beside <c>result</c> is kept for a list of records.</summary>
	[Fact]
	public async Task LegacyGetRecords_KeepsAMemberBesideTheResult()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"total":7,"result":[{"sys_id":"a"}]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		using ApiResponse<ServiceNowTableQueryResult> response = await client.GetRecordsAsync("incident", "active=true", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Null(response.Error);
		Assert.Equal("a", Assert.Single(response.Content!.Result)["sys_id"]);
		KeyValuePair<string, JsonElement> extra = Assert.Single(response.Content.AdditionalProperties);
		Assert.Equal("total", extra.Key);
		Assert.Equal(7, extra.Value.GetInt32());
	}

	/// <summary>Verifies the query string and the values read from a legacy list.</summary>
	[Fact]
	public async Task LegacyGetRecords_SendsTheQueryAndReadsInferredValues()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json($$"""{"result":[{{ANSWERED}}]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);
		ServiceNowParms parms = new()
		{
			DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.All,
			ExcludeReferenceLink = true,
			Fields = ["sys_id", "number"],
		};

		using ApiResponse<ServiceNowTableQueryResult> response = await client.GetRecordsAsync("incident", "active=true", limit: 5, query: parms, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Null(response.Error);
		Assert.Equal("?sysparm_query=active%3Dtrue&sysparm_limit=5&sysparm_display_value=all&sysparm_exclude_reference_link=True&sysparm_fields=sys_id%2Cnumber", handler.Requests[0].Uri!.Query);
		AssertInferredValues(Assert.Single(response.Content!.Result));
	}

	/// <summary>Verifies every parameter of an extended query, also when it is passed where the base type is declared.</summary>
	[Fact]
	public async Task GenericGets_SendTheQueryAndReadTheListedTypes()
	{
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"a"}]}"""),
			ScriptedStep.Json("""{"result":{"sys_id":"b"}}"""),
			ScriptedStep.Json("""{"result":[{"sys_id":{"value":"c","display_value":"C"}}]}"""),
			ScriptedStep.Json("""{"result":[{"sys_id":"d","count":3}]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);
		ServiceNowParmsExtended query = new("name=x")
		{
			Limit = 1,
			Offset = 2,
			NoCount = false,
			QueryCategory = "c",
			SuppressPaginationHeader = true,
			DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.False,
		};
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		using ApiResponse<IEnumerable<Dictionary<string, string>>> list = await client.GetAsync<Dictionary<string, string>>("incident", query, cancellationToken);
		using ApiResponse<ServiceNowResultStringValue> single = await client.GetAsync<ServiceNowResultStringValue>("incident", "b", (ServiceNowParms)query, cancellationToken);
		using ApiResponse<IEnumerable<ServiceNowResultFieldDataValue>> fields = await client.GetAsync<ServiceNowResultFieldDataValue>("incident", new ServiceNowParmsExtended(), cancellationToken);
		using ApiResponse<IEnumerable<JsonObject>> documents = await client.GetAsync<JsonObject>("incident", new ServiceNowParmsExtended(), cancellationToken);

		const string EXTENDED = "?sysparm_query=name%3Dx&sysparm_limit=1&sysparm_offset=2&sysparm_no_count=False&sysparm_query_category=c&sysparm_suppress_pagination_header=True&sysparm_display_value=false";
		Assert.Equal(EXTENDED, handler.Requests[0].Uri!.Query);
		Assert.Equal("?sysparm_display_value=false", handler.Requests[1].Uri!.Query);
		Assert.Equal("a", Assert.Single(list.Content!)["sys_id"]);
		Assert.Equal("b", single.Content!["sys_id"]);
		Assert.Equal("C", Assert.Single(fields.Content!)["sys_id"].DisplayValue);
		Assert.Equal(3, (int)Assert.Single(documents.Content!)["count"]!);
	}

	/// <summary>Verifies a type the client does not list is refused instead of being serialized by reflection, as a request and as a response.</summary>
	[Fact]
	public async Task ATypeOfTheHost_IsRefused()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Ok);
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		_ = await Assert.ThrowsAsync<NotSupportedException>(() => client.CreateAsync<HostRecord, JsonObject>("incident", new HostRecord(), cancellationToken: cancellationToken));
		using ApiResponse<ServiceNowTableRecordResult> value = await client.CreateRecordAsync("incident", new Dictionary<string, object> { ["u_host"] = new HostRecord() }, cancellationToken: cancellationToken);
		Assert.IsType<NotSupportedException>(value.Error?.InnerException);
		using ApiResponse<HostRecord> response = await client.GetAsync<HostRecord>("incident", "abc", cancellationToken: cancellationToken);

		Assert.IsType<NotSupportedException>(response.Error?.InnerException);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>Verifies a single JSON value and a plain object inside a dictionary record are written.</summary>
	[Fact]
	public async Task DictionaryValues_ThatNoContextCanList_AreWritten()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Ok);
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		using ApiResponse<ServiceNowTableRecordResult> response = await client.CreateRecordAsync(
			"incident",
			new Dictionary<string, object> { ["value"] = JsonValue.Create("v")!, ["empty"] = new object() },
			cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal("""{"value":"v","empty":{}}""", handler.Requests[0].Body);
	}

	/// <summary>Verifies an import posts the dictionary and reads the import set.</summary>
	[Fact]
	public async Task ImportPost_SendsTheDictionaryAndReadsTheImportSet()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"import_set":"IS1","staging_table":"u_import","result":[{"sys_id":"abc","status":"inserted"}]}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		using ApiResponse<ServiceNowImportSetResponse> response = await client.PostAsync("u_import", Record(), TestContext.Current.CancellationToken);

		Assert.Null(response.Error);
		Assert.Equal(SENT, handler.Requests[0].Body);
		Assert.Equal("IS1", response.Content!.ImportSet);
		Assert.Equal("inserted", Assert.Single(response.Content.Result).Status);
	}

	/// <summary>Verifies both attachment uploads read the attachment.</summary>
	[Fact]
	public async Task AttachmentUploads_ReadTheAttachment()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"result":{"sys_id":"att1","file_name":"log.txt"}}"""));
		using ServiceProvider provider = Build(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);
		using MemoryStream part = new([1, 2]);
		using MemoryStream file = new([3, 4]);

		using ApiResponse<ServiceNowAttachmentInfo> uploaded = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(part, "log.txt"), TestContext.Current.CancellationToken);
		using ApiResponse<ServiceNowAttachmentInfo> created = await client.CreateAttachmentFileAsync("incident", "abc", "log.txt", file, TestContext.Current.CancellationToken);

		Assert.Equal("log.txt", uploaded.Content?.FileName);
		Assert.Equal("att1", created.Content?.SysId);
		Assert.Equal("?table_name=incident&table_sys_id=abc&file_name=log.txt", handler.Requests[1].Uri!.Query);
	}

	private sealed class HostRecord
	{
		public string? Number { get; set; }
	}
}
