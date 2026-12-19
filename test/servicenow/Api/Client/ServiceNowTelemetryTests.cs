// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Api.Client.TestFixtures;

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>Proves what the ServiceNow clients count and time, and that no table, record or address is a tag.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTelemetryTests
{
	private const string REQUESTS = "servicenow.api.requests";
	private const string RETRIES = "servicenow.api.retries";
	private const string DURATION = "servicenow.api.duration";
	private const string METHOD = "servicenow.method";
	private const string OUTCOME = "servicenow.outcome";
	private const string CLIENT = "sn";

	private static ServiceProvider Build(ScriptedHttpMessageHandler handler)
		=> RetryTestHost.Build(CLIENT, handler, services => services.AddServiceNowTableApiClient(CLIENT).AddServiceNowImportApiClient(CLIENT));

	[Theory]
	[InlineData(HttpStatusCode.OK, "success", 0)]
	[InlineData(HttpStatusCode.NotFound, "client_error", 0)]
	[InlineData(HttpStatusCode.InternalServerError, "server_error", 3)]
	public async Task ACall_IsCountedOnce_ByItsMethodAndStatusClass(HttpStatusCode status, string outcome, int retries)
	{
		using ScriptedHttpMessageHandler handler = new(status == HttpStatusCode.OK ? ScriptedStep.Ok : ScriptedStep.Error(status));
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(CLIENT);
		using MeasurementRecorder telemetry = new();

		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("u_secret_table", "abc123", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, outcome));
		Assert.Equal(1, telemetry.Sum(REQUESTS, METHOD, "GetAsync"));
		Assert.Equal(1, telemetry.Count(DURATION, METHOD, "GetAsync"));
		Assert.Equal(retries, telemetry.Sum(RETRIES, METHOD, "GetAsync"));
		Assert.DoesNotContain(telemetry.TagValues, static value => value.Contains("u_secret_table", StringComparison.Ordinal) || value.Contains("abc123", StringComparison.Ordinal) || value.Contains("example", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ATransportFailure_IsCountedAsSuch()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.TransportFailure);
		using ServiceProvider provider = Build(handler);
		IServiceNowTableApiClient client = provider.GetRequiredKeyedService<IServiceNowTableApiClient>(CLIENT);
		using MeasurementRecorder telemetry = new();

		using ApiResponse<JsonObject> response = await client.GetAsync<JsonObject>("incident", "abc", cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "transport_error"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ACancelledCall_IsStillCounted(bool byTheClientTimeout)
	{
		using SilentHandler handler = new();
		ServiceCollection services = new();
		services.AddHttpClient(CLIENT, client =>
			{
				client.BaseAddress = new Uri(RetryTestHost.BASE_ADDRESS);
				client.Timeout = byTheClientTimeout ? TimeSpan.FromMilliseconds(100) : Timeout.InfiniteTimeSpan;
			})
			.ConfigurePrimaryHttpMessageHandler(() => handler);
		services.AddServiceNowTableApiClient(CLIENT);
		using ServiceProvider provider = services.BuildServiceProvider();
		using HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(CLIENT);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using MeasurementRecorder telemetry = new();

		Task<HttpResponseMessage> call = client.GetAsync(new Uri("api/now/table/incident", UriKind.Relative), caller.Token);

		if (!byTheClientTimeout)
		{
			await handler.Reached.Task;
			await caller.CancelAsync();
		}

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

		Assert.Equal(1, telemetry.Sum(REQUESTS, OUTCOME, "cancelled"));
		Assert.Equal(1, telemetry.Count(DURATION, OUTCOME, "cancelled"));
	}

	/// <summary>Never answers; only a cancellation ends a request.</summary>
	private sealed class SilentHandler : HttpMessageHandler
	{
		public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Reached.TrySetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);

			return new HttpResponseMessage(HttpStatusCode.OK);
		}
	}

	[Fact]
	public async Task ARequestOutsideTheClientInterfaces_IsCountedAsOther()
	{
		using ScriptedHttpMessageHandler handler = new(ScriptedStep.Ok);
		using ServiceProvider provider = Build(handler);
		using HttpClient raw = provider.GetRequiredService<IHttpClientFactory>().CreateClient(CLIENT);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("api/now/table/incident", UriKind.Relative));
		request.Options.Set(new HttpRequestOptionsKey<string>(HttpRequestMessageOptions.MethodName), "u_caller_value");
		using MeasurementRecorder telemetry = new();

		using HttpResponseMessage response = await raw.SendAsync(request, TestContext.Current.CancellationToken);

		Assert.Equal(1, telemetry.Sum(REQUESTS, METHOD, "other"));
		Assert.DoesNotContain("u_caller_value", telemetry.TagValues);
	}
}
