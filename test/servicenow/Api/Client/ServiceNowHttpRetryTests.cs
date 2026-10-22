// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Api.Client.TestFixtures;

using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Tests the retry-only resilience handler that every <c>AddServiceNow*ApiClient</c> registration installs on its
/// named HTTP client, driven through the public registration methods and the real keyed Refit clients.
/// </summary>
/// <remarks>
/// Every test runs the production defaults (3 retries, exponential backoff, <c>Retry-After</c>) except the base delay, which
/// is zero so the suite never waits. A single-step script repeats forever, so it models a persistent failure.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowHttpRetryTests
{
	private const string CLIENT_NAME = "sn";
	private const string TABLE_KEY = "sn-table";
	private const string IMPORT_KEY = "sn-import";
	private const string ATTACHMENT_KEY = "sn-attachment";
	private const string API_KEY = "sn-api";

	private static ScriptedStep ServiceUnavailable => ScriptedStep.Error(HttpStatusCode.ServiceUnavailable);

	private static ScriptedStep TooManyRequests => ScriptedStep.Error(HttpStatusCode.TooManyRequests);

	private static ServiceProvider BuildTable(ScriptedHttpMessageHandler handler, Action<HttpRetryStrategyOptions>? tune = null, TimeProvider? timeProvider = null)
		=> RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME), tune, timeProvider);

	private static ServiceProvider BuildImport(ScriptedHttpMessageHandler handler)
		=> RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME));

	private static JsonObject NewRecord() => new() { ["short_description"] = "printer on fire" };

	#region Safe methods

	/// <summary>
	/// Verifies a GET that meets 503 twice is retried and the caller sees the eventual success.
	/// </summary>
	[Fact]
	public async Task Get_IsRetried_WhenServiceNowAnswers503ThenSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.NotNull(response.Content);
		Assert.Equal(3, handler.CallCount);
	}

	/// <summary>
	/// Verifies each transient status is retried on a GET until the retries run out: 1 attempt plus 3 retries.
	/// </summary>
	[Theory]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	public async Task Get_IsRetried_WhenStatusIsTransient(HttpStatusCode status)
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(status));
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(status, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies a GET that fails with a client error is returned at once: retrying cannot change the answer.
	/// </summary>
	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public async Task Get_IsNotRetried_WhenStatusIsAClientError(HttpStatusCode status)
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(status), ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(status, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies that when the retries run out the caller gets the last 503 as an <see cref="ApiResponse{T}"/>, not an exception.
	/// </summary>
	[Fact]
	public async Task Get_ReturnsTheLast503_WhenRetriesAreExhausted()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.False(response.IsSuccessStatusCode);
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies a transport failure on a GET is retried like a transient status.
	/// </summary>
	[Fact]
	public async Task Get_IsRetried_WhenTheTransportFails()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.TransportFailure, ScriptedStep.TransportFailure, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(3, handler.CallCount);
	}

	/// <summary>
	/// Verifies that when the retries run out on a transport failure the caller gets the same error Refit reports without retries.
	/// </summary>
	[Fact]
	public async Task Get_ReportsTheLastTransportFailure_WhenRetriesAreExhausted()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.TransportFailure);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.False(response.IsSuccessStatusCode);
		Assert.IsType<HttpRequestException>(response.Error!.InnerException);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies a GET on the Import Set client is retried too: the rule follows the method, not the client.
	/// </summary>
	[Fact]
	public async Task ImportGet_IsRetried_WhenServiceNowAnswers503ThenSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.OkImport);
		using ServiceProvider provider = BuildImport(handler);
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.GetAsync("u_import", "abc", TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
	}

	#endregion

	#region Unsafe methods

	/// <summary>
	/// Verifies an Import Set POST is never replayed after a 5xx or a timeout: the import may already have run.
	/// </summary>
	[Theory]
	[InlineData(HttpStatusCode.RequestTimeout)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	public async Task ImportPost_IsNotRetried_WhenStatusIsTransientButNot429(HttpStatusCode status)
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(status), ScriptedStep.OkImport);
		using ServiceProvider provider = BuildImport(handler);
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.PostAsync("u_import", new Dictionary<string, object> { ["u_name"] = "x" }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(status, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a Table API POST that meets 503 is not retried.
	/// </summary>
	[Fact]
	public async Task Post_IsNotRetried_WhenServiceNowAnswers503()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a PATCH that meets 503 is not retried.
	/// </summary>
	[Fact]
	public async Task Patch_IsNotRetried_WhenServiceNowAnswers503()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.UpdateAsync<JsonObject, JsonObject>("incident", "abc", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a DELETE that meets 503 is not retried.
	/// </summary>
	[Fact]
	public async Task Delete_IsNotRetried_WhenServiceNowAnswers503()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.DeleteAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a POST whose transport fails is reported at once, with no second attempt: the request may have reached ServiceNow.
	/// </summary>
	[Fact]
	public async Task Post_IsNotRetried_WhenTheTransportFails()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.TransportFailure, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.False(response.IsSuccessStatusCode);
		Assert.IsType<HttpRequestException>(response.Error!.InnerException);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a POST rejected with 429 is retried and replays the identical body: ServiceNow refused it before processing.
	/// </summary>
	[Fact]
	public async Task Post_IsRetriedWithTheSameBody_WhenServiceNowAnswers429ThenSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
		Assert.Contains("printer on fire", handler.Requests[0].Body, StringComparison.Ordinal);
		Assert.Equal(handler.Requests[0].Body, handler.Requests[1].Body);
		Assert.All(handler.Requests, request => Assert.Equal(HttpMethod.Post, request.Method));
	}

	/// <summary>
	/// Verifies an Import Set POST rejected with 429 is retried until the retries run out: 1 attempt plus 3 retries.
	/// </summary>
	[Fact]
	public async Task ImportPost_IsRetriedUntilExhausted_WhenServiceNowKeepsAnswering429()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests);
		using ServiceProvider provider = BuildImport(handler);
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.PostAsync("u_import", new Dictionary<string, object> { ["u_name"] = "x" }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies a multipart attachment upload rejected with 429 is retried and re-sends the whole file, not an empty body.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_ReplaysTheFile_WhenServiceNowAnswers429ThenSucceeds()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok);
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
		Assert.All(handler.Requests, request => Assert.Contains("attachment-bytes", request.Body, StringComparison.Ordinal));
	}


	/// <summary>
	/// Verifies the documented limit of the upload retry: a stream that cannot be rewound cannot be sent a second time, so the retry of a rejected upload fails loudly with
	/// the transport's "already read" error instead of sending an empty or partial file.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_FailsLoudlyOnTheReplay_WhenTheStreamCannotBeRewound()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok) { StreamsRequestContent = true };
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using ForwardOnlyStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.False(response.IsSuccessStatusCode);
		Assert.IsType<InvalidOperationException>(response.Error?.InnerException);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies that a stream that can be rewound is sent again in full, with the transport streaming the content on every attempt.
	/// </summary>
	[Fact]
	public async Task AttachmentUpload_ReplaysTheStream_WhenTheTransportStreamsAndTheStreamCanBeRewound()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(TooManyRequests, ScriptedStep.Ok) { StreamsRequestContent = true };
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME));
		IServiceNowAttachmentApiClient client = provider.GetRequiredKeyedService<IServiceNowAttachmentApiClient>(ATTACHMENT_KEY);
		using MemoryStream file = new("attachment-bytes"u8.ToArray());

		// Act
		using ApiResponse<ServiceNowAttachmentInfo> response = await client.UploadAttachmentAsync("incident", "abc", new StreamPart(file, "log.txt", "text/plain"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Equal(2, handler.CallCount);
	}

	#endregion

	#region Retry-After and the delay cap

	/// <summary>
	/// Verifies the <c>Retry-After</c> header, not the zero base delay, decides how long the strategy waits.
	/// </summary>
	[Fact]
	public async Task RetryAfter_IsHonoured_WhenWithinTheCap()
	{
		// Arrange
		RecordingTimeProvider timeProvider = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable, "7"), ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler, timeProvider: timeProvider);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Contains(TimeSpan.FromSeconds(7), timeProvider.Delays);
	}

	/// <summary>
	/// Verifies a <c>Retry-After</c> beyond the default 30 second <c>MaxDelay</c> is capped to it.
	/// </summary>
	[Fact]
	public async Task RetryAfter_IsCappedAtTheDefaultMaxDelay_WhenLonger()
	{
		// Arrange
		RecordingTimeProvider timeProvider = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable, "3600"), ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler, timeProvider: timeProvider);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Contains(TimeSpan.FromSeconds(30), timeProvider.Delays);
		Assert.DoesNotContain(TimeSpan.FromSeconds(3600), timeProvider.Delays);
	}

	/// <summary>
	/// Verifies a host-configured <c>MaxDelay</c> replaces the 30 second default as the cap on <c>Retry-After</c>.
	/// </summary>
	[Fact]
	public async Task RetryAfter_IsCappedAtTheConfiguredMaxDelay_WhenLonger()
	{
		// Arrange
		RecordingTimeProvider timeProvider = new();
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Error(HttpStatusCode.ServiceUnavailable, "3600"), ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler, options =>
		{
			options.Delay = TimeSpan.Zero;
			options.MaxDelay = TimeSpan.FromSeconds(5);
		}, timeProvider);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.True(response.IsSuccessStatusCode);
		Assert.Contains(TimeSpan.FromSeconds(5), timeProvider.Delays);
		Assert.DoesNotContain(TimeSpan.FromSeconds(3600), timeProvider.Delays);
	}

	#endregion

	#region One retry layer per HTTP client name

	/// <summary>
	/// Verifies a Table client and an Import client on one HTTP client name share a single retry layer: 1 attempt plus 3 retries, not 16.
	/// </summary>
	[Fact]
	public async Task TableAndImportOnTheSameName_GetOneRetryLayer_ForATableGet()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services
			.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME)
			.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME));
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies the same pair, registered in the other order, still yields one retry layer for an Import Set GET.
	/// </summary>
	[Fact]
	public async Task ImportAndTableOnTheSameName_GetOneRetryLayer_ForAnImportGet()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services
			.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME)
			.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME));
		IServiceNowImportApiClient client = provider.GetRequiredKeyedService<IServiceNowImportApiClient>(IMPORT_KEY);

		// Act
		using ApiResponse<ServiceNowImportSetResponse> response = await client.GetAsync("u_import", "abc", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	/// <summary>
	/// Verifies all four registration methods on one HTTP client name, and a repeated registration, still yield one retry layer.
	/// </summary>
	[Fact]
	public async Task AllRegistrationMethodsOnTheSameName_GetOneRetryLayer()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		using ServiceProvider provider = RetryTestHost.Build(CLIENT_NAME, handler, services => services
			.AddServiceNowApiClient(API_KEY, CLIENT_NAME)
			.AddServiceNowAttachmentApiClient(ATTACHMENT_KEY, CLIENT_NAME)
			.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME)
			.AddServiceNowTableApiClient("sn-table-again", CLIENT_NAME)
			.AddServiceNowImportApiClient(IMPORT_KEY, CLIENT_NAME));
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(4, handler.CallCount);
	}

	#endregion

	#region Options

	/// <summary>
	/// Verifies two HTTP client names do not share retry options: tuning one leaves the other on the defaults.
	/// </summary>
	[Fact]
	public async Task DifferentNames_DoNotShareOptions()
	{
		// Arrange
		using ScriptedHttpMessageHandler alphaHandler = new(ServiceUnavailable);
		using ScriptedHttpMessageHandler betaHandler = new(ServiceUnavailable);
		ServiceCollection services = new();
		RetryTestHost.AddScriptedClient(services, "alpha", alphaHandler);
		RetryTestHost.AddScriptedClient(services, "beta", betaHandler);
		services.AddServiceNowTableApiClient("alpha-key", "alpha");
		services.AddServiceNowTableApiClient("beta-key", "beta");
		services.Configure<HttpRetryStrategyOptions>("alpha", options =>
		{
			options.Delay = TimeSpan.Zero;
			options.MaxRetryAttempts = 1;
		});
		services.Configure<HttpRetryStrategyOptions>("beta", RetryTestHost.NoDelay);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		using ApiResponse<JsonObject> alpha = await provider.GetRequiredKeyedService<IServiceNowTableApiClient>("alpha-key").GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);
		using ApiResponse<JsonObject> beta = await provider.GetRequiredKeyedService<IServiceNowTableApiClient>("beta-key").GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, alphaHandler.CallCount);
		Assert.Equal(4, betaHandler.CallCount);
	}

	/// <summary>
	/// Verifies that without an explicit <c>httpClientName</c> the options name is the service key.
	/// </summary>
	[Fact]
	public async Task Options_AreNamedAfterTheServiceKey_WhenNoHttpClientNameIsGiven()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		using ServiceProvider provider = RetryTestHost.Build(
			"keyed-only",
			handler,
			services => services.AddServiceNowTableApiClient("keyed-only"),
			options =>
			{
				options.Delay = TimeSpan.Zero;
				options.MaxRetryAttempts = 2;
			});
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>("keyed-only");

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(3, handler.CallCount);
	}

	/// <summary>
	/// Verifies the documented defaults when the host configures nothing.
	/// </summary>
	[Fact]
	public void Options_HaveTheDocumentedDefaults_WhenTheHostConfiguresNothing()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddServiceNowTableApiClient("defaults");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		HttpRetryStrategyOptions options = provider.GetRequiredService<IOptionsMonitor<HttpRetryStrategyOptions>>().Get("defaults");

		// Assert
		Assert.Equal(3, options.MaxRetryAttempts);
		Assert.Equal(Polly.DelayBackoffType.Exponential, options.BackoffType);
		Assert.True(options.UseJitter);
		Assert.Equal(TimeSpan.FromSeconds(2), options.Delay);
		Assert.Equal(TimeSpan.FromSeconds(30), options.MaxDelay);
		Assert.True(options.ShouldRetryAfterHeader);
	}

	/// <summary>
	/// Verifies options configured before the client is registered survive: the ServiceNow defaults never overwrite them.
	/// </summary>
	[Fact]
	public async Task Options_ConfiguredBeforeRegistration_AreHonoured()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		ServiceCollection services = new();
		RetryTestHost.AddScriptedClient(services, CLIENT_NAME, handler);
		services.Configure<HttpRetryStrategyOptions>(CLIENT_NAME, options =>
		{
			options.Delay = TimeSpan.Zero;
			options.MaxRetryAttempts = 1;
			options.MaxDelay = TimeSpan.FromSeconds(2);
		});
		services.AddServiceNowTableApiClient(TABLE_KEY, CLIENT_NAME);
		using ServiceProvider provider = services.BuildServiceProvider();
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, handler.CallCount);
		Assert.Equal(TimeSpan.FromSeconds(2), provider.GetRequiredService<IOptionsMonitor<HttpRetryStrategyOptions>>().Get(CLIENT_NAME).MaxDelay);
	}

	/// <summary>
	/// Verifies a host predicate can only narrow what is retried: one that rejects everything turns the retries off.
	/// </summary>
	[Fact]
	public async Task Retries_CanBeDisabled_WithAPredicateThatRejectsEverything()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable);
		using ServiceProvider provider = BuildTable(handler, options =>
		{
			options.Delay = TimeSpan.Zero;
			options.ShouldHandle = static _ => ValueTask.FromResult(false);
		});
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	/// <summary>
	/// Verifies a host predicate cannot widen the unsafe-method rule: a POST is still retried on 429 only, even when the predicate accepts 503.
	/// </summary>
	[Fact]
	public async Task PostRule_HoldsForAPermissivePredicate()
	{
		// Arrange
		using ScriptedHttpMessageHandler handler = new(ServiceUnavailable, ScriptedStep.Ok);
		using ServiceProvider provider = BuildTable(handler, options =>
		{
			options.Delay = TimeSpan.Zero;
			options.ShouldHandle = static _ => ValueTask.FromResult(true);
		});
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(TABLE_KEY);

		// Act
		using ApiResponse<JsonObject> response = await client.CreateAsync<JsonObject, JsonObject>("incident", NewRecord(), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Equal(1, handler.CallCount);
	}

	#endregion
}
