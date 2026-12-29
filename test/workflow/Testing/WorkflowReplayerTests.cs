// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that a recorded history is replayed against the workflow it names.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowReplayerTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Replay_TheUnchangedWorkflow_Replays()
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(ReplayWorkflows.Register()).Replay(history);

		Assert.Equal(new WorkflowReplayResult(WorkflowReplayOutcome.Replayed, Message: null, UsedRedactedHistory: false), result);
		result.EnsureDeterministic();
	}

	[Theory]
	[InlineData(nameof(OrderChange.RenamedStep))]
	[InlineData(nameof(OrderChange.TimerInPlaceOfStep))]
	public async Task Replay_AnotherTaskWhereAStepWas_IsNonDeterministic(string change)
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(ReplayWorkflows.Register(Enum.Parse<OrderChange>(change))).Replay(history);

		// The message of the engine names the recorded step.
		Assert.Equal(WorkflowReplayOutcome.NonDeterministic, result.Outcome);
		Assert.Contains("Charge", result.Message, StringComparison.Ordinal);
		WorkflowReplayException failure = Assert.Throws<WorkflowReplayException>(result.EnsureDeterministic);
		Assert.Contains(result.Message!, failure.Message, StringComparison.Ordinal);
	}

	// The name is registered in the second case, under another version.
	[Theory]
	[InlineData("Other", "1")]
	[InlineData(ReplayWorkflows.NAME, "2")]
	public async Task Replay_AWorkflowThatIsNotRegistered_IsUnknown(string name, string version)
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(builder => builder.AddWorkflow(static _ => throw new InvalidOperationException(), name, version))
			.Replay(history);

		Assert.Equal(WorkflowReplayOutcome.UnknownWorkflow, result.Outcome);
		Assert.Contains("'Order' (version '1')", result.Message, StringComparison.Ordinal);
	}

	// Replay runs no step: a step or entity that cannot even be built must not matter.
	[Fact]
	public async Task Replay_WithStepsAndEntitiesThatCannotBeBuilt_NeverBuildsThem()
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);
		WorkflowReplayer replayer = new(builder =>
		{
			ReplayWorkflows.Register()(builder);
			builder
				.AddStep(static _ => throw new InvalidOperationException("A step was built."), "Reserve", "1")
				.AddEntity(static _ => throw new InvalidOperationException("An entity was built."), "counter");
			builder.AddAnnotatedStepsFromInterface<IOrderSteps>();
		});

		Assert.Equal(WorkflowReplayOutcome.Replayed, replayer.Replay(history).Outcome);
	}

	// A host that resolves steps by a prefix or lists them from a source hands the replayer the same registrations.
	[Fact]
	public async Task Replay_WithAStepPrefixAndACatalogueSource_NeverBuildsThem()
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);
		WorkflowReplayer replayer = new(builder =>
		{
			ReplayWorkflows.Register()(builder);
			builder
				.AddStepPrefix("Tools/", static (_, _) => throw new InvalidOperationException("A prefixed step was built."))
				.AddStepCatalogSource(static (_, _) => throw new InvalidOperationException("A catalogue source was built."));
		});

		Assert.Equal(WorkflowReplayOutcome.Replayed, replayer.Replay(history).Outcome);
	}

	[Fact]
	public async Task Replay_AHistoryOfAHostWithItsOwnSerializer_ReadsItWithThatSerializer()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			ReplayWorkflows.RegisterWithSteps,
			new WorkflowTestEnvironmentOptions { ConfigureServices = static services => services.AddSingleton<IPayloadSerializer>(new StringifyingSerializer()) },
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(ReplayWorkflows.NAME, "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			WorkflowSnapshot state = await environment.WaitForCompletionAsync(instance.InstanceId, Ct).ConfigureAwait(true);
			Assert.Equal(WorkflowStatus.Completed, state.Status);
			WorkflowHistory history = await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true);

			WorkflowReplayResult with = new WorkflowReplayer(ReplayWorkflows.Register(), static services => services.AddSingleton<IPayloadSerializer>(new StringifyingSerializer())).Replay(history);
			WorkflowReplayResult without = new WorkflowReplayer(ReplayWorkflows.Register()).Replay(history);

			Assert.Equal(WorkflowReplayOutcome.Replayed, with.Outcome);
			Assert.NotEqual(WorkflowReplayOutcome.Replayed, without.Outcome);
		}
	}
}
