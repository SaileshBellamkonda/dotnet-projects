// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.DTFx.Test.Activities;
using GoldBull.Agent.DTFx.Test.Activities.Impl;
using GoldBull.Agent.DTFx.Test.Models;
using GoldBull.Agent.DTFx.Test.Orchestrators;
using GoldBull.DTFx.Activities.Http;

namespace GoldBull.Agent.DTFx.Test;

/// <summary>
/// End-to-end coverage for the <c>Agent.DTFx.Test</c> scenario, without a Docker engine: its orchestrations and activities run on a real Durable Task worker, dispatched over
/// gRPC by an in-process Durable Task server with EF Core in-memory storage, and the outcome is read back from the server the way a task-hub client reads it.
/// </summary>
/// <remarks>
/// <para>
/// What the sample orchestrations do swallows most failures on purpose (they report through a custom status or write a console line), so a state of <c>Completed</c> alone proves
/// little. Each test therefore also checks what only a real run could have produced: the measurements the activities record, the results that reached the history, or the
/// requests that reached the HTTP handler.
/// </para>
/// <para>
/// The database scenario of the sample talks to a real PostgreSQL server and lives in <see cref="AgentDTFxTestDatabaseIntegrationTests"/> (trait <c>Category=Docker</c>).
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AgentDTFxTestIntegrationTests
{
	private const string WEATHER_BODY = """[{"date":"2025-01-02","temperatureC":-3,"summary":"Freezing"}]""";

	/// <summary>
	/// Verifies the sample's <c>TestOrchestration</c> (version V1): it calls two keyed activity clients twice each, all four calls reach their activities, and because the orchestration
	/// records a custom status only for a call that failed, a healthy run leaves that status empty.
	/// </summary>
	[Fact]
	public async Task TestOrchestration_WithBothKeyedActivityClients_CompletesAndRecordsNoFailedCall()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using DurableTaskTestHost host = await SampleHosts.StartAsync(
			configureServices: null,
			worker => _ = worker.AddAnnotatedOrchestrationsFrom(typeof(TestOrchestration)),
			cancellationToken);
		using MeasurementCollector measurements = new(host.Services.GetRequiredService<IMeterFactory>(), nameof(TestActivities));

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration), "V1", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		await AssertCompletedAsync(host, instance, state);
		Assert.Equal(2, measurements.CountOfVersion("V1"));
		Assert.Equal(2, measurements.CountOfVersion("V2"));
		Assert.Equal(4, measurements.Measurements.Count);
		string? customStatus = DurableTaskTestHost.ReadCustomStatus(state);
		Assert.True(string.IsNullOrEmpty(customStatus), $"Expected no failed call to be recorded, but the custom status is '{customStatus}'.");
	}

	/// <summary>
	/// Verifies the failure path of the sample's <c>TestOrchestration</c> (version V1): when every call to the second activity client fails, the orchestration catches each failure,
	/// records which call failed in its custom status, and still completes; the calls to the first client are unaffected.
	/// </summary>
	[Fact]
	public async Task TestOrchestration_WhenTheSecondActivityClientFails_CompletesAndRecordsTheFailedCalls()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using DurableTaskTestHost host = await SampleHosts.StartAsync(
			// Registered after the sample's own registration, so it replaces the implementation behind the second key.
			services => _ = services.AddKeyedTransient<ITestActivities, FailingTestActivities>(SampleHosts.SERVICE_TWO),
			worker => _ = worker.AddAnnotatedOrchestrationsFrom(typeof(TestOrchestration)),
			cancellationToken);
		using MeasurementCollector measurements = new(host.Services.GetRequiredService<IMeterFactory>(), nameof(TestActivities));

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration), "V1", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		await AssertCompletedAsync(host, instance, state);
		Assert.Equal(";C2A1;C2A2", DurableTaskTestHost.ReadCustomStatus(state));

		// Only the first client's two calls reached the real activities.
		Assert.Equal(1, measurements.CountOfVersion("V1"));
		Assert.Equal(1, measurements.CountOfVersion("V2"));
		Assert.Equal(2, measurements.Measurements.Count);
	}

	/// <summary>
	/// Verifies the sample's <c>TestOrchestration1</c> (version V1): the generic JSON activity parses a JSON text into the requested model, and the follow-up call to the first activity
	/// only happens because that parse succeeded. The orchestration swallows every failure, so the results in the history carry the proof.
	/// </summary>
	[Fact]
	public async Task TestOrchestration1V1_WithAGenericJsonActivity_ParsesTheModelAndCallsTheFollowUpActivity()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using DurableTaskTestHost host = await SampleHosts.StartAsync(
			configureServices: null,
			worker => _ = worker.AddAnnotatedOrchestrationsFrom(typeof(TestOrchestration1)),
			cancellationToken);
		using MeasurementCollector measurements = new(host.Services.GetRequiredService<IMeterFactory>(), nameof(TestActivities));

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration1), "V1", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		await AssertCompletedAsync(host, instance, state);
		IReadOnlyList<string> results = await host.GetActivityResultsAsync(instance);
		Assert.Equal(2, results.Count);

		TestModel01? parsed = DurableTaskTestHost.Decode<TestModel01>(results[0]);
		Assert.NotNull(parsed);
		Assert.Equal(SampleHosts.SERVICE_ONE, parsed.ServiceName);
		Assert.Equal(new DateTime(2025, 12, 31, 23, 59, 59, DateTimeKind.Utc), parsed.Start.ToUniversalTime());
		Assert.Equal(TestFlags.None, parsed.Flags);

		TestModel01? echoed = DurableTaskTestHost.Decode<TestModel01>(results[1]);
		Assert.NotNull(echoed);
		Assert.Equal(SampleHosts.SERVICE_ONE, echoed.ServiceName);
		Assert.Equal(TestFlags.SkipContent, echoed.Flags);

		// Only the follow-up call records a measurement: the generic JSON activity records none of its own.
		Assert.Equal(1, measurements.CountOfVersion("V1"));
		_ = Assert.Single(measurements.Measurements);
	}

	/// <summary>
	/// Verifies the sample's <c>TestOrchestration1</c> (version V2) over the JSON HTTP activities: the orchestration's GET reaches the weather endpoint through the real HTTP client stack,
	/// and the JSON body of the 200 response comes back as parsed content.
	/// </summary>
	[Fact]
	public async Task TestOrchestration1V2_WithASuccessfulWeatherEndpoint_SendsTheGetAndReturnsTheParsedContent()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using CannedJsonHttpHandler weather = new(HttpStatusCode.OK, WEATHER_BODY);
		await using DurableTaskTestHost host = await SampleHosts.StartWithWeatherAsync(weather, cancellationToken);

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration1), "V2", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		await AssertCompletedAsync(host, instance, state);
		CannedJsonHttpHandler.Request request = Assert.Single(weather.Requests);
		Assert.Equal("GET", request.Method);
		Assert.Equal("/WeatherForecast", request.PathAndQuery);

		string result = Assert.Single(await host.GetActivityResultsAsync(instance));
		JsonHttpResponseV1? response = DurableTaskTestHost.Decode<JsonHttpResponseV1>(result);
		Assert.NotNull(response);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(response.IsSuccessCode());
		JArray forecasts = Assert.IsType<JArray>(response.Content);
		Assert.Equal("Freezing", forecasts[0]["summary"]!.Value<string>());
		Assert.Null(response.RawContent);
	}

	/// <summary>
	/// Verifies the sample's <c>TestOrchestration1</c> (version V2) when the weather endpoint fails: the orchestration asks for <c>OnErrorReturnContent</c>, so the error does not fail the
	/// activity or the orchestration, and the response carries the status code and the raw error body instead of parsed content.
	/// </summary>
	[Fact]
	public async Task TestOrchestration1V2_WithAFailingWeatherEndpoint_ReturnsTheStatusCodeAndTheRawErrorBody()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		const string ERROR_BODY = "the forecast service is down";
		using CannedJsonHttpHandler weather = new(HttpStatusCode.InternalServerError, ERROR_BODY, "text/plain");
		await using DurableTaskTestHost host = await SampleHosts.StartWithWeatherAsync(weather, cancellationToken);

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration1), "V2", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		await AssertCompletedAsync(host, instance, state);
		_ = Assert.Single(weather.Requests);

		string result = Assert.Single(await host.GetActivityResultsAsync(instance));
		JsonHttpResponseV1? response = DurableTaskTestHost.Decode<JsonHttpResponseV1>(result);
		Assert.NotNull(response);
		Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
		Assert.False(response.IsSuccessCode());
		Assert.Null(response.Content);
		Assert.Equal(ERROR_BODY, response.RawContent);
	}

	/// <summary>
	/// Verifies the sample's <c>TestOrchestration1</c> (version V3) when the database cannot be reached: the Npgsql database activity fails, the orchestration lets the failure propagate, and
	/// it ends as failed with that activity's reason as its output. (The same orchestration against a live server is covered by <see cref="AgentDTFxTestDatabaseIntegrationTests"/>.)
	/// </summary>
	[Fact]
	public async Task TestOrchestration1V3_WithAnUnreachableDatabase_FailsWithTheActivityFailure()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using DurableTaskTestHost host = await SampleHosts.StartWithDatabaseAsync("Host=127.0.0.1;Port=1;Username=nobody;Password=nobody;Database=nothing;Timeout=5", cancellationToken);

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(TestOrchestration1), "V3", new TestOrchInput { Start = DateTime.UtcNow });
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, state.OrchestrationStatus);
		Assert.Empty(await host.GetActivityResultsAsync(instance));

		// The reason is the driver's own text, which is not asserted: what matters is that the orchestration reports the failure of the database activity as its own.
		using JsonDocument history = JsonDocument.Parse(await host.GetHistoryAsync(instance));
		JsonElement[] events = [.. history.RootElement.EnumerateArray()];
		JsonElement scheduled = Assert.Single(events, static entry => entry.GetProperty("eventType").GetString() == "TaskScheduled");
		Assert.Equal("PTest/Database/Scalar", scheduled.GetProperty("name").GetString());
		JsonElement failed = Assert.Single(events, static entry => entry.GetProperty("eventType").GetString() == "TaskFailed");
		Assert.Equal(scheduled.GetProperty("eventId").GetInt32(), failed.GetProperty("taskScheduledId").GetInt32());
		string? reason = failed.GetProperty("reason").GetString();
		Assert.False(string.IsNullOrWhiteSpace(reason));
		Assert.Equal(reason, state.Output);
	}

	private static async Task AssertCompletedAsync(DurableTaskTestHost host, OrchestrationInstance instance, OrchestrationState state)
	{
		if (state.OrchestrationStatus != OrchestrationStatus.Completed)
		{
			Assert.Fail($"The orchestration finished as {state.OrchestrationStatus}, not Completed. Output: {state.Output}{Environment.NewLine}History: {await host.GetHistoryAsync(instance)}");
		}
	}
}
