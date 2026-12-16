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
public sealed partial class ServiceNowTransformingHandlerTests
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
