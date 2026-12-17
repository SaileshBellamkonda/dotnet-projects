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
public sealed partial class ServiceNowHttpRetryTests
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
}
