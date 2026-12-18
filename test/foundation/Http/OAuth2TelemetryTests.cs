// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>Proves what the OAuth2 token handler counts and times.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2TelemetryTests
{
	private const string REQUESTS = "http.oauth2.token.requests";
	private const string DURATION = "http.oauth2.token.duration";
	private const string OUTCOME = "http.oauth2.outcome";

	private static readonly Uri _resource = new("resource", UriKind.Relative);

	[Fact]
	public async Task TheFirstCallAcquiresAToken_AndTheSecondReusesIt()
	{
		using OAuth2Harness harness = new();
		using HttpClient client = harness.CreateApiClient();
		using MeasurementRecorder telemetry = new();

		_ = await client.GetAsync(_resource, TestContext.Current.CancellationToken);
		_ = await client.GetAsync(_resource, TestContext.Current.CancellationToken);

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "acquired"));
		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "reused"));
		Assert.Single(telemetry.TagValues, static value => value == "acquired");
		Assert.DoesNotContain("client", telemetry.TagValues);
	}

	[Fact]
	public async Task ARejectedToken_IsReplaced_AndCountedAsRefreshedAfter401()
	{
		using OAuth2Harness harness = new(api: request => Task.FromResult(new HttpResponseMessage(
			request.Authorization == "Bearer t2" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized)));
		using HttpClient client = harness.CreateApiClient();
		using MeasurementRecorder telemetry = new();

		_ = await client.GetAsync(_resource, TestContext.Current.CancellationToken);

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "acquired"));
		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "refreshed_after_401"));
	}

	[Fact]
	public async Task ATokenEndpointThatFails_IsCountedAsFailed_AndTheFailureGoesOn()
	{
		using OAuth2Harness harness = new(tokenStatus: HttpStatusCode.InternalServerError);
		using HttpClient client = harness.CreateApiClient();
		using MeasurementRecorder telemetry = new();

		await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(_resource, TestContext.Current.CancellationToken));

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "failed"));
		Assert.Single(telemetry.TagValues, static value => value == "failed");
	}

	[Fact]
	public async Task ACallCancelledWhileItWaitsForAToken_IsCountedAsCancelled()
	{
		TaskCompletionSource<HttpResponseMessage> never = new();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using OAuth2Harness harness = new(configureServices: services => services.AddHttpClient("token")
			.ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(async _ =>
			{
				await caller.CancelAsync().ConfigureAwait(false);
				return await never.Task.WaitAsync(caller.Token).ConfigureAwait(false);
			})));
		using HttpClient client = harness.CreateApiClient();
		using MeasurementRecorder telemetry = new();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync(_resource, caller.Token));

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "cancelled"));
		Assert.Equal(0, telemetry.Sum(REQUESTS, OUTCOME, "failed"));
	}

	[Fact]
	public async Task ACallCancelledBehindAnotherTokenCall_IsCountedAsCancelled()
	{
		TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<HttpResponseMessage> never = new();
		using CancellationTokenSource first = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using CancellationTokenSource second = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using OAuth2Harness harness = new(configureServices: services => services.AddHttpClient("token")
			.ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(async _ =>
			{
				reached.TrySetResult();
				return await never.Task.WaitAsync(first.Token).ConfigureAwait(false);
			})));
		using HttpClient client = harness.CreateApiClient();
		using MeasurementRecorder telemetry = new();

		Task<HttpResponseMessage> holding = client.GetAsync(_resource, first.Token);
		await reached.Task.ConfigureAwait(true);
		Task<HttpResponseMessage> waiting = client.GetAsync(_resource, second.Token);
		await second.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "cancelled"));

		await first.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => holding);
	}

	[Fact]
	public async Task EveryCallOfTheTokenEndpoint_IsTimed()
	{
		using OAuth2Harness harness = new(api: request => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));
		using HttpClient client = harness.CreateApiClient();
		using MeasurementRecorder telemetry = new();

		_ = await client.GetAsync(_resource, TestContext.Current.CancellationToken);
		_ = await client.GetAsync(_resource, TestContext.Current.CancellationToken);

		Assert.Equal(harness.TokenEndpoint.Requests.Count, telemetry.DurationCount(DURATION));
	}
}
