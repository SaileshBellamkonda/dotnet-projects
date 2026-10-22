// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using GoldBull.ServiceNow.Api.Client.TestFixtures;

using Microsoft.Extensions.Http.Resilience;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Tests the response transformer that the Table, Attachment and unified <c>AddServiceNow*ApiClient</c> registrations
/// install on their named HTTP client, driven through the public registration methods and the real generated Refit clients.
/// </summary>
/// <remarks>
/// <para>
/// The transformer unwraps ServiceNow's <c>{"result": ...}</c> envelope for the generic Table and Attachment client methods and
/// leaves everything else alone: the six legacy table methods (whose return types model the envelope themselves), the Import Set
/// client, errors, bodies without content, and bodies that are not a JSON object with a <c>result</c> property.
/// </para>
/// <para>
/// Unless a test says otherwise the retry layer is switched off (a predicate that handles nothing), so each call reaches the scripted
/// handler once. Tests that must prove a response is left untouched put a <see cref="ResponseSpy"/> in front of the whole pipeline: it
/// sees the response exactly as the Refit client receives it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTransformingHandlerTests
{
	private const string CLIENT_NAME = "sn";
	private const string TABLE_KEY = "sn-table";
	private const string IMPORT_KEY = "sn-import";
	private const string ATTACHMENT_KEY = "sn-attachment";
	private const string API_KEY = "sn-api";

	private const string INCIDENT = """{"sys_id":"abc","number":"INC0010001","short_description":"printer on fire"}""";
	private const string INCIDENT_ENVELOPE = $$"""{"result":{{INCIDENT}}}""";
	private const string INCIDENT_LIST_ENVELOPE = """{"result":[{"sys_id":"a","number":"INC1","short_description":"one"},{"sys_id":"b","number":"INC2","short_description":"two"}]}""";
	private const string NOT_FOUND = """{"error":{"message":"No Record found","detail":"Record doesn't exist or ACL restricts the record retrieval"},"status":"failure"}""";
	private const string ATTACHMENT_ENVELOPE = """{"result":{"sys_id":"att1","file_name":"log.txt","table_name":"incident","table_sys_id":"abc","size_bytes":"16"}}""";

	private static ScriptedStep Envelope => ScriptedStep.Json(INCIDENT_ENVELOPE);

	private static IncidentRecord NewRecord() => new() { ShortDescription = "printer on fire" };

	private static void DisableRetries(HttpRetryStrategyOptions options) => options.ShouldHandle = static _ => ValueTask.FromResult(false);

	private static ServiceProvider Build(ScriptedHttpMessageHandler handler, Action<IServiceCollection> register, Action<HttpRetryStrategyOptions>? tune = null)
		=> RetryTestHost.Build(CLIENT_NAME, handler, register, tune ?? DisableRetries);

	// A handler passed as outermost wraps the whole pipeline, so it must be registered before the ServiceNow registration adds the transformer.
	private static ServiceProvider BuildTable(ScriptedHttpMessageHandler handler, DelegatingHandler? outermost = null, RefitSettings? settings = null)
		=> Build(handler, services =>
		{
			if (outermost is not null)
			{
				services.AddHttpClient(CLIENT_NAME).AddHttpMessageHandler(() => outermost);
			}

			services.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME, settings: settings ?? IncidentJsonContext.CreateSettings());
		});

	private static ServiceProvider BuildApi(ScriptedHttpMessageHandler handler)
		=> Build(handler, services => services.AddServiceNowApiClient(API_KEY, CLIENT_NAME, IncidentJsonContext.CreateSettings()));

	private static ServiceProvider BuildAttachment(ScriptedHttpMessageHandler handler)
		=> Build(handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));

	private static void AssertIncident(IncidentRecord? record)
	{
		Assert.NotNull(record);
		Assert.Equal("abc", record.SysId);
		Assert.Equal("INC0010001", record.Number);
		Assert.Equal("printer on fire", record.ShortDescription);
	}

	private static string RequestPath(ScriptedHttpMessageHandler handler, int index = 0) => handler.Requests[index].Uri!.AbsolutePath;

	#region Single record

	/// <summary>
	/// Verifies a GET by id fills the DTO from the <c>result</c> object, not from the envelope around it.
	/// </summary>
	[Fact]
	public async Task GetById_UnwrapsTheResultObject()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		AssertIncident(response.Content);
		Assert.Equal("/api/now/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies the versioned GET by id unwraps the result as well.
	/// </summary>
	[Fact]
	public async Task GetById_Versioned_UnwrapsTheResultObject()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", "v1", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v1/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a created record comes back as a <see cref="ServiceNowResultStringValue"/> holding the record's fields.
	/// </summary>
	[Fact]
	public async Task Create_UnwrapsTheResult_IntoAServiceNowResultStringValue()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowResultStringValue> response = await client.CreateAsync<IncidentRecord, ServiceNowResultStringValue>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("abc", response.Content["sys_id"]);
		Assert.Equal("INC0010001", response.Content["number"]);
		Assert.Equal(HttpMethod.Post, handler.Requests[0].Method);
		Assert.Equal("/api/now/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a created record fills a plain DTO.
	/// </summary>
	[Fact]
	public async Task Create_UnwrapsTheResult_IntoADto()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.CreateAsync<IncidentRecord, IncidentRecord>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		AssertIncident(response.Content);
		Assert.Contains("printer on fire", handler.Requests[0].Body, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the versioned create unwraps the result.
	/// </summary>
	[Fact]
	public async Task Create_Versioned_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.CreateAsync<IncidentRecord, IncidentRecord>("incident", "v2", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v2/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies an updated record comes back as a <see cref="ServiceNowResultStringValue"/> holding the record's fields.
	/// </summary>
	[Fact]
	public async Task Update_UnwrapsTheResult_IntoAServiceNowResultStringValue()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowResultStringValue> response = await client.UpdateAsync<IncidentRecord, ServiceNowResultStringValue>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("abc", response.Content["sys_id"]);
		Assert.Equal(HttpMethod.Patch, handler.Requests[0].Method);
		Assert.Equal("/api/now/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies an updated record fills a plain DTO.
	/// </summary>
	[Fact]
	public async Task Update_UnwrapsTheResult_IntoADto()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.UpdateAsync<IncidentRecord, IncidentRecord>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
	}

	/// <summary>
	/// Verifies the versioned update unwraps the result.
	/// </summary>
	[Fact]
	public async Task Update_Versioned_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.UpdateAsync<IncidentRecord, IncidentRecord>("incident", "abc", "v2", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v2/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a replaced record comes back as a <see cref="ServiceNowResultStringValue"/> holding the record's fields.
	/// </summary>
	[Fact]
	public async Task Replace_UnwrapsTheResult_IntoAServiceNowResultStringValue()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowResultStringValue> response = await client.ReplaceAsync<IncidentRecord, ServiceNowResultStringValue>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("abc", response.Content["sys_id"]);
		Assert.Equal(HttpMethod.Put, handler.Requests[0].Method);
		Assert.Equal("/api/now/table/incident/abc", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a replaced record fills a plain DTO.
	/// </summary>
	[Fact]
	public async Task Replace_UnwrapsTheResult_IntoADto()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.ReplaceAsync<IncidentRecord, IncidentRecord>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
	}

	/// <summary>
	/// Verifies the versioned replace unwraps the result.
	/// </summary>
	[Fact]
	public async Task Replace_Versioned_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.ReplaceAsync<IncidentRecord, IncidentRecord>("incident", "abc", "v2", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal("/api/now/v2/table/incident/abc", RequestPath(handler));
	}

	#endregion

	#region Record lists

	/// <summary>
	/// Verifies a list GET fills the records from the <c>result</c> array.
	/// </summary>
	[Fact]
	public async Task GetList_UnwrapsTheResultArray()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IEnumerable<IncidentRecord>> response = await client.GetAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("INC1,INC2", string.Join(',', response.Content.Select(record => record.Number)));
		Assert.Equal("/api/now/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies the versioned list GET unwraps the result array.
	/// </summary>
	[Fact]
	public async Task GetList_Versioned_UnwrapsTheResultArray()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IEnumerable<IncidentRecord>> response = await client.GetAsync<IncidentRecord>("incident", "v2", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Count());
		Assert.Equal("/api/now/v2/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies <see cref="IServiceNowTableApiClient.QueryAsync{TResp}"/> streams the records of every page, unwrapped, and follows <c>X-Total-Count</c>.
	/// </summary>
	[Fact]
	public async Task QueryAsync_UnwrapsEveryPage()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"a","number":"INC1"},{"sys_id":"b","number":"INC2"}]}""", "3"),
			ScriptedStep.Json("""{"result":[{"sys_id":"c","number":"INC3"}]}""", "3"));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		List<IncidentRecord> records = [];

		// Act
		await foreach (IncidentRecord record in client.QueryAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), cancellationToken: TestContext.Current.CancellationToken))
		{
			records.Add(record);
		}

		// Assert
		Assert.Equal("INC1,INC2,INC3", string.Join(',', records.Select(record => record.Number)));
		Assert.Equal(2, handler.CallCount);
		Assert.Contains("sysparm_offset=0", handler.Requests[0].Uri!.Query, StringComparison.Ordinal);
		Assert.Contains("sysparm_offset=2", handler.Requests[1].Uri!.Query, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the versioned <see cref="IServiceNowTableApiClient.QueryAsync{TResp}"/> unwraps its pages too.
	/// </summary>
	[Fact]
	public async Task QueryAsync_Versioned_UnwrapsEveryPage()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"a","number":"INC1"}]}""", "2"),
			ScriptedStep.Json("""{"result":[{"sys_id":"b","number":"INC2"}]}""", "2"));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		List<IncidentRecord> records = [];

		// Act
		await foreach (IncidentRecord record in client.QueryAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), "v1", TestContext.Current.CancellationToken))
		{
			records.Add(record);
		}

		// Assert
		Assert.Equal("INC1,INC2", string.Join(',', records.Select(record => record.Number)));
		Assert.All(handler.Requests, request => Assert.Equal("/api/now/v1/table/incident", request.Uri!.AbsolutePath));
	}

	/// <summary>
	/// Verifies <see cref="ServiceNowTableApiClientExtensions.GetFieldsNamesAlternateAsync"/> reads the field names from the unwrapped record.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAlternateAsync_ReadsTheFieldNames_FromTheUnwrappedRecord()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json("""{"result":[{"sys_id":"1","number":"INC1","short_description":"x"}]}"""));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		string table = $"x_alt_{Guid.NewGuid():N}";

		// Act
		IEnumerable<string> names = await client.GetFieldsNamesAlternateAsync(table, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("sys_id,number,short_description", string.Join(',', names));
	}

	/// <summary>
	/// Verifies <see cref="ServiceNowTableApiClientExtensions.GetFieldsNamesAsync"/> walks sys_db_object and sys_dictionary through unwrapped results.
	/// </summary>
	[Fact]
	public async Task GetFieldsNamesAsync_ReadsTheFieldNames_FromUnwrappedResults()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(
			ScriptedStep.Json("""{"result":[{"sys_id":"S1"}]}"""),
			ScriptedStep.Json("""{"result":{"name":"x_table","super_class":""}}"""),
			ScriptedStep.Json("""{"result":[{"element":"alpha"},{"element":"beta"}]}"""));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);
		string table = $"x_full_{Guid.NewGuid():N}";

		// Act
		IEnumerable<string> names = await client.GetFieldsNamesAsync(table, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha,beta", string.Join(',', names));
		Assert.Equal(3, handler.CallCount);
	}

	#endregion

	#region Deleting

	/// <summary>
	/// Verifies a delete answered with 204 No Content succeeds with no content: there is nothing to unwrap.
	/// </summary>
	[Fact]
	public async Task Delete_Succeeds_WhenServiceNowAnswers204()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(new ScriptedStep(HttpStatusCode.NoContent, string.Empty, null));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.DeleteAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
		Assert.Null(response.Error);
		Assert.Equal(string.Empty, spy.Body);
		Assert.Equal(HttpMethod.Delete, handler.Requests[0].Method);
	}

	#endregion

	#region Legacy methods

	/// <summary>
	/// Verifies <c>GetRecordsAsync</c> still sees the envelope: <see cref="ServiceNowTableQueryResult.Result"/> holds the rows.
	/// </summary>
	[Fact]
	public async Task LegacyGetRecordsAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE, "2"));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableQueryResult> response = await client.GetRecordsAsync("incident", "active=true", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Result.Count());
		Assert.Equal("/api/now/v2/table/incident", RequestPath(handler));
	}

	/// <summary>
	/// Verifies <c>CreateRecordAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyCreateRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.CreateRecordAsync("incident", new Dictionary<string, object> { ["short_description"] = "printer on fire" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies <c>GetRecordByIdAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyGetRecordByIdAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.GetRecordByIdAsync("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
		Assert.Empty(response.Content.AdditionalProperties);
	}

	/// <summary>
	/// Verifies <c>UpdateRecordAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyUpdateRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.UpdateRecordAsync("incident", "abc", new Dictionary<string, object> { ["state"] = "7" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies <c>ReplaceRecordAsync</c> still sees the envelope: <see cref="ServiceNowTableRecordResult.Result"/> holds the record.
	/// </summary>
	[Fact]
	public async Task LegacyReplaceRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.ReplaceRecordAsync("incident", "abc", new Dictionary<string, object> { ["state"] = "7" }, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies <c>DeleteRecordAsync</c> still sees the envelope when ServiceNow answers with one.
	/// </summary>
	[Fact]
	public async Task LegacyDeleteRecordAsync_StillSeesTheEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<ServiceNowTableRecordResult> response = await client.DeleteRecordAsync("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.True(response.Content.Result.ContainsKey("sys_id"));
	}

	/// <summary>
	/// Verifies a legacy method and its generic twin, which share one URL template, are told apart by the method name: only the generic one is unwrapped.
	/// </summary>
	[Fact]
	public async Task SameUrl_UnwrapsTheGenericMethodOnly()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> generic = await client.GetAsync<IncidentRecord>("incident", "abc", "v2", cancellationToken: TestContext.Current.CancellationToken);
		using ApiResponse<ServiceNowTableRecordResult> legacy = await client.GetRecordByIdAsync("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(RequestPath(handler, 0), RequestPath(handler, 1));
		AssertIncident(generic.Content);
		Assert.NotNull(legacy.Content);
		Assert.True(legacy.Content.Result.ContainsKey("sys_id"));
	}

	#endregion

	#region Unified client

	/// <summary>
	/// Verifies the unified client unwraps the generic table methods it inherits.
	/// </summary>
	[Fact]
	public async Task UnifiedClient_UnwrapsTheTableCalls()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope, ScriptedStep.Json(INCIDENT_LIST_ENVELOPE), Envelope);
		using ServiceProvider provider = BuildApi(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		// Act
		using ApiResponse<IncidentRecord> byId = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);
		using ApiResponse<IEnumerable<IncidentRecord>> list = await client.GetAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);
		using ApiResponse<IncidentRecord> created = await client.CreateAsync<IncidentRecord, IncidentRecord>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(byId.Content);
		Assert.NotNull(list.Content);
		Assert.Equal(2, list.Content.Count());
		AssertIncident(created.Content);
	}

	/// <summary>
	/// Verifies the unified client leaves its legacy table methods enveloped.
	/// </summary>
	[Fact]
	public async Task UnifiedClient_KeepsTheEnvelopeOfTheLegacyMethods()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT_LIST_ENVELOPE));
		using ServiceProvider provider = BuildApi(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		// Act
		using ApiResponse<ServiceNowTableQueryResult> response = await client.GetRecordsAsync("incident", "active=true", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Result.Count());
	}

	/// <summary>
	/// Verifies the unified client's Import Set calls keep their <c>import_set</c> and <c>staging_table</c> members next to <c>result</c>.
	/// </summary>
	[Fact]
	public async Task UnifiedClient_LeavesTheImportCallsAlone()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.OkImport);
		using ServiceProvider provider = BuildApi(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> posted = await client.PostAsync("u_import", new Dictionary<string, object> { ["u_name"] = "x" }, TestContext.Current.CancellationToken);
		using ApiResponse<ServiceNowImportSetResponse> fetched = await client.GetAsync("u_import", "abc", TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(posted.Content);
		Assert.Equal("IS1", posted.Content.ImportSet);
		Assert.Equal("u_import", posted.Content.StagingTable);
		Assert.NotNull(fetched.Content);
		Assert.Equal("IS1", fetched.Content.ImportSet);
		Assert.Equal("u_import", fetched.Content.StagingTable);
	}

	/// <summary>
	/// Verifies an Import Set client that shares its HTTP client with a Table client, and so runs through the transformer, still keeps its envelope.
	/// </summary>
	[Fact]
	public async Task ImportClient_SharingTheHttpClientWithATableClient_KeepsItsEnvelope()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.OkImport);
		using ServiceProvider provider = Build(handler, services => services
			.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME)
			.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME));
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.GetAsync("u_import", "abc", TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(response.Content);
		Assert.Equal("IS1", response.Content.ImportSet);
		Assert.Equal("u_import", response.Content.StagingTable);
	}

	#endregion

	#region Attachments

	/// <summary>
	/// Verifies a multipart upload fills <see cref="ServiceNowAttachmentInfo"/> from the <c>result</c> object.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(ATTACHMENT_ENVELOPE));
		using ServiceProvider provider = BuildAttachment(handler);
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal("att1", response.Content.SysId);
		Assert.Equal("log.txt", response.Content.FileName);
		Assert.Equal("/api/now/attachment/upload", RequestPath(handler));
	}

	/// <summary>
	/// Verifies a raw binary upload, with and without an API version, fills <see cref="ServiceNowAttachmentInfo"/> from the <c>result</c> object.
	/// </summary>
	[Fact]
	public async Task AttachmentFile_UnwrapsTheResult()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(ATTACHMENT_ENVELOPE));
		using ServiceProvider provider = BuildAttachment(handler);
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());
		using MemoryStream versionedFile = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> plain = await client.CreateAttachmentFileAsync("incident", "abc", "log.txt", file, TestContext.Current.CancellationToken);
		using ApiResponse<ServiceNowAttachmentInfo> versioned = await client.CreateAttachmentFileAsync("incident", "abc", "log.txt", versionedFile, "v1", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("att1", plain.Content?.SysId);
		Assert.Equal("att1", versioned.Content?.SysId);
		Assert.Equal("/api/now/attachment/file", RequestPath(handler, 0));
		Assert.Equal("/api/now/v1/attachment/file", RequestPath(handler, 1));
	}

	/// <summary>
	/// Verifies the unified client unwraps an attachment upload.
	/// </summary>
	[Fact]
	public async Task UnifiedClient_UnwrapsAnAttachmentUpload()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(ATTACHMENT_ENVELOPE));
		using ServiceProvider provider = BuildApi(handler);
		IServiceNowApiClient client = provider.GetRequiredKeyedService<IServiceNowApiClient>(API_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("att1", response.Content?.SysId);
	}

	#endregion

	#region Left untouched

	/// <summary>
	/// Verifies an error response is passed on as it came: the <c>error</c> body is the exception content and nothing is rewritten.
	/// </summary>
	[Fact]
	public async Task Error_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.NotFound, NOT_FOUND, "application/json"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Null(response.Content);
		Assert.Equal(NOT_FOUND, Assert.IsType<ApiException>(response.Error).Content);
		Assert.Equal(NOT_FOUND, spy.Body);
	}

	/// <summary>
	/// Verifies a 200 with an empty body is passed on as it came: there is no JSON to read, so the body and its headers are not replaced.
	/// </summary>
	[Fact]
	public async Task EmptyBody_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.OK, string.Empty, "application/json"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(string.Empty, spy.Body);
		Assert.Equal(0L, spy.ContentLength);
		Assert.Equal("application/json", spy.ContentType?.MediaType);
	}

	/// <summary>
	/// Verifies a body that is not JSON by its media type is passed on as it came, even when its text happens to be an envelope.
	/// </summary>
	[Fact]
	public async Task NonJsonMediaType_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.OK, INCIDENT_ENVELOPE, "text/html"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(INCIDENT_ENVELOPE, spy.Body);
		Assert.Equal("text/html", spy.ContentType?.MediaType);
	}

	/// <summary>
	/// Verifies a JSON body without a <c>result</c> property is passed on byte for byte and still fills the DTO.
	/// </summary>
	[Fact]
	public async Task JsonWithoutResult_IsLeftUntouched()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(INCIDENT));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal(INCIDENT, spy.Body);
		Assert.Equal(Encoding.UTF8.GetByteCount(INCIDENT), spy.ContentLength);
	}

	/// <summary>
	/// Verifies a JSON array at the root is passed on untouched and still fills the list: only an object can carry a <c>result</c>.
	/// </summary>
	[Fact]
	public async Task JsonArrayRoot_IsLeftUntouched()
	{
		// Arrange
		const string Body = """[{"sys_id":"a","number":"INC1"},{"sys_id":"b","number":"INC2"}]""";
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(Body));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IEnumerable<IncidentRecord>> response = await client.GetAsync<IncidentRecord>("incident", new ServiceNowParmsExtended("active=true"), TestContext.Current.CancellationToken);

		// Assert
		Assert.NotNull(response.Content);
		Assert.Equal(2, response.Content.Count());
		Assert.Equal(Body, spy.Body);
	}

	/// <summary>
	/// Verifies a body that is not valid JSON is passed on as it came: the transformer never turns a parse failure into an exception.
	/// </summary>
	[Fact]
	public async Task MalformedJson_IsLeftUntouched()
	{
		// Arrange
		const string Body = """{"result":{"sys_id":""";
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Json(Body));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(Body, spy.Body);
		Assert.NotNull(response.Error);
	}

	/// <summary>
	/// Verifies a structured-syntax JSON media type (<c>+json</c>) is unwrapped like <c>application/json</c>.
	/// </summary>
	[Fact]
	public async Task PlusJsonMediaType_IsUnwrapped()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Of(HttpStatusCode.OK, INCIDENT_ENVELOPE, "application/hal+json"));
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal(INCIDENT, spy.Body);
		Assert.Equal("application/hal+json", spy.ContentType?.MediaType);
	}

	/// <summary>
	/// Verifies an unwrapped body keeps the original content headers, with a content length that describes the new body.
	/// </summary>
	[Fact]
	public async Task Unwrapping_KeepsTheContentType_AndRecomputesTheLength()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		using ResponseSpy spy = new();
		using ServiceProvider provider = BuildTable(handler, spy);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
		Assert.Equal(INCIDENT, spy.Body);
		Assert.Equal("application/json", spy.ContentType?.MediaType);
		Assert.Equal("utf-8", spy.ContentType?.CharSet);
		Assert.Equal(Encoding.UTF8.GetByteCount(INCIDENT), spy.ContentLength);
	}

	#endregion

	#region Registration and retries

	/// <summary>
	/// Verifies a client registered with explicit <see cref="RefitSettings"/> is unwrapped as well.
	/// </summary>
	[Fact]
	public async Task ExplicitRefitSettings_StillUnwrap()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(Envelope);
		RefitSettings settings = new(new SystemTextJsonContentSerializer(new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = IncidentJsonContext.Default }));
		using ServiceProvider provider = BuildTable(handler, settings: settings);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		AssertIncident(response.Content);
	}

	/// <summary>
	/// Verifies a GET that meets 503 and is retried ends with the unwrapped record of the eventual 200.
	/// </summary>
	[Fact]
	public async Task Get_EndsUnwrapped_WhenARetriedRequestSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable), Envelope);
		using ServiceProvider provider = Build(handler, services => services.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME, IncidentJsonContext.CreateSettings()), RetryTestHost.NoDelay);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, handler.CallCount);
		AssertIncident(response.Content);
	}

	/// <summary>
	/// Verifies the response is unwrapped too when the retry layer was installed first (by an Import Set registration) and so wraps the transformer.
	/// </summary>
	[Fact]
	public async Task Get_EndsUnwrapped_WhenTheRetryLayerWasInstalledFirst()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable), Envelope);
		using ServiceProvider provider = Build(
			handler,
			services => services
				.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME)
				.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME, IncidentJsonContext.CreateSettings()),
			RetryTestHost.NoDelay);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<IncidentRecord> response = await client.GetAsync<IncidentRecord>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, handler.CallCount);
		AssertIncident(response.Content);
	}

	#endregion

	/// <summary>
	/// A record DTO with the members of the test payloads.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by System.Text.Json when a response is deserialized.")]
	internal sealed class IncidentRecord
	{
		[JsonPropertyName("sys_id")]
		public string? SysId { get; set; }

		[JsonPropertyName("number")]
		public string? Number { get; set; }

		[JsonPropertyName("short_description")]
		public string? ShortDescription { get; set; }
	}

	/// <summary>
	/// A handler placed in front of the whole pipeline that remembers the last response exactly as the Refit client receives it.
	/// </summary>
	private sealed class ResponseSpy : DelegatingHandler
	{
		/// <summary>
		/// Gets the body of the last response, or <see langword="null"/> before any response.
		/// </summary>
		public string? Body { get; private set; }

		/// <summary>
		/// Gets the <c>Content-Type</c> of the last response.
		/// </summary>
		public MediaTypeHeaderValue? ContentType { get; private set; }

		/// <summary>
		/// Gets the <c>Content-Length</c> of the last response.
		/// </summary>
		public long? ContentLength { get; private set; }

		/// <inheritdoc/>
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
			Body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			ContentType = response.Content.Headers.ContentType;
			ContentLength = response.Content.Headers.ContentLength;
			return response;
		}
	}
}
