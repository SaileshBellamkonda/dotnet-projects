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
