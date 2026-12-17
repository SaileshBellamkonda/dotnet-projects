// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Api.Client.TestFixtures;

using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace GoldBull.ServiceNow.Api.Client;

public sealed partial class ServiceNowHttpRetryTests
{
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
