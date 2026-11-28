// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Agent.Test.Models;
using GoldBull.Agent.Test.Steps;
using GoldBull.Agent.Test.Steps.Impl;
using GoldBull.Agent.Test.Workflows;

namespace GoldBull.Agent.Test;

/// <summary>
/// Groups every test class sharing this project's own <see cref="PostgreSqlContainerFixture"/> instance — separate
/// from <c>Workflow.Store.PostgreSQL.Tests</c>'s own collection of the same fixture type, since xUnit collections
/// are scoped per test assembly.
/// </summary>
[CollectionDefinition(nameof(AgentTestPostgreSqlCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit collection-definition marker type; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix",
	Justification = "xUnit's own convention for a collection-definition marker type is an '*Collection' suffix.")]
public sealed class AgentTestPostgreSqlCollection : ICollectionFixture<PostgreSqlContainerFixture>;

/// <summary>
/// End-to-end coverage for the <c>Agent.Test</c> scenario: real workflows and steps, dispatched by
/// the first-party hosting layer (<see cref="Host.CreateEmptyApplicationBuilder(HostApplicationBuilderSettings)"/>
/// + <c>AddWorkflowWorker</c>/<c>AddWorkflowClient</c>), persisted through the real PostgreSQL provider
/// against a live Testcontainers-hosted server — not a mock <c>IWorkflowStore</c>.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="AgentTestPostgreSqlCollection"/>.</param>
[Collection(nameof(AgentTestPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AgentTestIntegrationTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TestWorkflow_DispatchesBothClientsThroughARealHostAndStore_AndCompletes()
	{
		List<string> testStepMeasurements = [];
		using MeterListener listener = CreateTestStepListener(testStepMeasurements);
		listener.Start();

		using IHost host = BuildHost($"agent-test-{Guid.NewGuid():N}", workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(TestWorkflow));
			workerBuilder.AddAnnotatedStepsFromInterface<ITestSteps>("service1");
			workerBuilder.AddAnnotatedStepsFromInterface<ITestSteps>("service2");
		});

		await host.StartAsync(TestContext.Current.CancellationToken);
		try
		{
			WorkflowClient client = host.Services.GetRequiredService<WorkflowClient>();

			// The name/version the workflow was registered under, not its CLR type: the dispatcher resolves by
			// what [Workflow] declared, so an instance started under any other name would sit forever,
			// unclaimed by anything.
			WorkflowInstanceId instance = await client.StartWorkflowAsync(
				nameof(TestWorkflow), "V1", new TestWorkflowInput { Start = DateTime.UtcNow }, TestContext.Current.CancellationToken);
			WorkflowSnapshot? state = await client.WaitForCompletionAsync(
				instance.InstanceId, instance.ExecutionId, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

			// Asserted rather than left to a null-reference below: a workflow that is dispatched but never
			// progresses reads as a timeout, and the difference between "failed" and "still Running" is the first
			// thing worth knowing.
			Assert.NotNull(state);
			Assert.Equal(WorkflowStatus.Completed, state.Status);

			// The custom status is built up by ExecuteAsync itself, one segment per successful step call — a
			// signal that only a real, in-order execution of all four calls could have produced. OnGetStatus()'s
			// return value is JSON-serialized before landing in the snapshot's CustomStatus (custom status is
			// modeled as an arbitrary serializable object, not a raw string), so it round-trips through
			// System.Text.Json here rather than comparing the raw field.
			Assert.Equal(";C1A1;C2A1;C1A2;C2A2", JsonSerializer.Deserialize<string>(state.CustomStatus!));
		}
		finally
		{
			await host.StopAsync(TestContext.Current.CancellationToken);
		}

		// Two clients x two step versions = four dispatched TestSteps invocations. Checked after
		// completion, not merely WorkflowStatus.Completed alone: a broken DI registration for
		// TestSteps (for example, a missing AddMetrics()) surfaces as a step failure that
		// TestWorkflow's own logic would never swallow — but this assertion also guards against a
		// vacuously "completed" workflow whose steps never actually ran.
		Assert.Equal(4, testStepMeasurements.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TestWorkflow1V1_RoundTripsAGenericJsonStepIntoAFollowUpStepCall_AndCompletes()
	{
		List<string> testStepMeasurements = [];
		using MeterListener listener = CreateTestStepListener(testStepMeasurements);
		listener.Start();

		using IHost host = BuildHost($"agent-test-{Guid.NewGuid():N}", workerBuilder =>
		{
			workerBuilder.AddAnnotatedWorkflowsFrom(typeof(TestWorkflow1));
			workerBuilder.AddAnnotatedStepsFromInterface<ITestSteps>("service1");
		});

		await host.StartAsync(TestContext.Current.CancellationToken);
		try
		{
			WorkflowClient client = host.Services.GetRequiredService<WorkflowClient>();
			WorkflowInstanceId instance = await client.StartWorkflowAsync(
				nameof(TestWorkflow1), "V1", new TestWorkflowInput { Start = DateTime.UtcNow }, TestContext.Current.CancellationToken);
			WorkflowSnapshot? state = await client.WaitForCompletionAsync(
				instance.InstanceId, instance.ExecutionId, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

			Assert.NotNull(state);
			Assert.True(state.Status == WorkflowStatus.Completed, $"Status={state.Status} Output={state.Output} Failure={state.FailureDetails}");
		}
		finally
		{
			await host.StopAsync(TestContext.Current.CancellationToken);
		}

		// StepV3Async (the generic JSON step) records no counter of its own — only the follow-up
		// StepV1Async call does, and it only happens if the response StepV3Async deserialized was
		// non-null and its ServiceName flowed through, per TestWorkflow1.ExecuteV1Async.
		Assert.Single(testStepMeasurements);
	}

	/// <summary>
	/// Builds a hermetic host wired against this fixture's shared PostgreSQL container: a fresh task hub, the real
	/// storage provider, the first-party client/worker hosting layer, and <see cref="TestSteps"/> registered
	/// under both keys the moved workflows resolve.
	/// </summary>
	/// <param name="hubName">A unique task hub name, isolating this test's instances from every other test's.</param>
	/// <param name="configureWorker">Registers the workflows/steps this test exercises.</param>
	/// <returns>The built, not-yet-started host.</returns>
	private IHost BuildHost(string hubName, Action<IWorkflowWorkerBuilder> configureWorker)
	{
		HostApplicationBuilder builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());

		// TestSteps/TestClassTask both take IMeterFactory — without this, DI resolution fails at dispatch
		// time, which the moved workflows' own exception handling could otherwise mask as a quietly
		// "completed" run that never actually exercised a step.
		builder.Services.AddMetrics();

		builder.Services.AddSingleton(fixture.DataSource);
		builder.Services.AddPostgreSqlWorkflowStore(options => options.HubName = hubName);
		builder.Services.AddWorkflowClient();
		builder.Services.AddKeyedTransient<ITestSteps, TestSteps>("service1");
		builder.Services.AddKeyedTransient<ITestSteps, TestSteps>("service2");
		builder.Services.AddWorkflowWorker(configureWorker);

		return builder.Build();
	}

	/// <summary>
	/// Starts listening for every measurement <see cref="TestSteps"/>' <c>test_step</c> counters record,
	/// so a test can assert real step execution happened rather than inferring it from workflow status
	/// alone.
	/// </summary>
	/// <param name="measurements">The list each observed measurement's instrument name is appended to.</param>
	/// <returns>The configured, not-yet-started listener.</returns>
	private static MeterListener CreateTestStepListener(List<string> measurements)
	{
		MeterListener meterListener = new()
		{
			InstrumentPublished = (instrument, publishingListener) =>
			{
				if (instrument.Meter.Name == nameof(TestSteps))
				{
					publishingListener.EnableMeasurementEvents(instrument);
				}
			},
		};
		meterListener.SetMeasurementEventCallback<long>((instrument, _, _, _) => measurements.Add(instrument.Name));
		return meterListener;
	}
}
