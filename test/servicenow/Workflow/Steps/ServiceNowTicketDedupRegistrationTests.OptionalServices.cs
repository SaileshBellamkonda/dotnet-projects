// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Internal;

namespace GoldBull.ServiceNow.Workflow.Steps;

public sealed partial class ServiceNowTicketDedupRegistrationTests
{
	#region Optional services

	/// <summary>
	/// Verifies that the steps work when the host registers no logger for them: a failed query still fails the step, and nothing throws for the missing logger.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithoutALogger_StillRunsAndFailsTheStepNormally()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => StubServiceNowHandler.Json(HttpStatusCode.NotFound, """{"error":{"message":"gone"},"status":"failure"}"""));
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		services.AddSingleton<ILogger<ServiceNowTicketDedupSteps>>(static _ => null!);
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("HTTP 404", failure.Message, StringComparison.Ordinal);
		Assert.Single(stub.Requests);
	}

	/// <summary>
	/// Verifies that the steps create their instruments from a meter factory the host registered.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithAMeterFactory_CreatesTheInstrumentsFromIt()
	{
		// Arrange
		using TestMeterFactory meters = new();
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		services.AddSingleton<IMeterFactory>(meters);
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, meters.Total("step.servicenow_ticket_dedup.query.runs"));
	}

	/// <summary>
	/// Verifies that the steps fall back to the shared infrastructure meter, and log nothing, when they are given neither a meter factory nor a
	/// logger. The container cannot show it: the HTTP client factory it needs registers a meter factory of its own, so the steps are built by hand over the registered client.
	/// </summary>
	[Fact]
	public async Task ServiceNowTicketDedupSteps_WithoutAMeterFactoryAndALogger_UsesTheSharedMeter()
	{
		// Arrange
		List<string> published = [];
		using MeterListener listener = new()
		{
			InstrumentPublished = (instrument, source) =>
			{
				if (ReferenceEquals(instrument.Meter, WorkflowInfrastructureMeter.Instance) && instrument.Name.StartsWith("step.servicenow_ticket_dedup.", StringComparison.Ordinal))
				{
					source.EnableMeasurementEvents(instrument);
				}
			},
		};
		listener.SetMeasurementEventCallback<long>((instrument, _, _, _) =>
		{
			lock (published)
			{
				published.Add(instrument.Name);
			}
		});
		listener.Start();

		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddServiceNowTableApiClient("ServiceNow");
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ServiceNowTicketDedupSteps steps = new(provider.GetRequiredKeyedService<IServiceNowTableApiClient>("ServiceNow"), JsonLogicEngine.Default, logger: null, meterFactory: null);

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		lock (published)
		{
			Assert.Contains("step.servicenow_ticket_dedup.query.runs", published);
		}
	}

	#endregion
}
