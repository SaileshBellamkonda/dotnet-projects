// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Testing;

/// <summary>Tests that changed code is reported even when it does not contradict a recorded task.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayFindingTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(nameof(OrderChange.ExtraStepAtTheEnd))]
	[InlineData(nameof(OrderChange.RemovedStep))]
	[InlineData(nameof(OrderChange.DifferentResult))]
	[InlineData(nameof(OrderChange.Fails))]
	public async Task Replay_ChangedEnding_IsNonDeterministic(string change)
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(ReplayWorkflows.Register(Enum.Parse<OrderChange>(change))).Replay(history);

		Assert.Equal(WorkflowReplayOutcome.NonDeterministic, result.Outcome);
		Assert.NotNull(result.Message);

		// Names only: neither the input nor a result of the history turns up.
		Assert.DoesNotContain("Ada", result.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("charged", result.Message, StringComparison.Ordinal);
	}

	// Recording a version key is how a workflow is changed without breaking the instances that run.
	[Fact]
	public async Task Replay_CodeThatAsksForANewVersionKeyAfterAllRecordedWork_Replays()
	{
		WorkflowHistory history = await ReplayWorkflows.RecordAsync(Ct).ConfigureAwait(true);

		WorkflowReplayResult result = new WorkflowReplayer(ReplayWorkflows.Register(OrderChange.NewVersionKeyAtTheEnd)).Replay(history);

		Assert.Equal(WorkflowReplayOutcome.Replayed, result.Outcome);
	}

	[Theory]
	[InlineData("[\"Ada\"]")]
	[InlineData("{}")]
	public void Replay_AnUnreadableHistory_SaysWhy(string answer)
	{
		WorkflowReplayResult result = new WorkflowReplayer(ReplayWorkflows.Register()).Replay(WorkflowHistory.FromApiResponse(answer));

		Assert.Equal(WorkflowReplayOutcome.Unreadable, result.Outcome);
		Assert.NotNull(result.Message);
		Assert.Throws<WorkflowReplayException>(result.EnsureDeterministic);
	}

	// The history stops before the order was charged, as that of an instance still running does.
	[Fact]
	public async Task Replay_CodeThatEndsWhereTheHistoryShowsARunningInstance_IsNonDeterministic()
	{
		WorkflowTestEnvironment environment = await WorkflowTestEnvironment.StartAsync(
			builder =>
			{
				ReplayWorkflows.Register()(builder);
				builder.AddFakeStep("Reserve", "1", static _ => new Greeting { Text = "reserved" });
				builder.AddStep(static _ => new NeverReturningStep(), "Charge", "1");
			},
			new WorkflowTestEnvironmentOptions { RealTimeout = TimeSpan.FromSeconds(1) },
			Ct).ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(ReplayWorkflows.NAME, "1", new Person { Name = "Ada" }, Ct).ConfigureAwait(true);
			await Assert.ThrowsAsync<WorkflowTestException>(() => environment.RunToIdleAsync(Ct)).ConfigureAwait(true);
			WorkflowHistory history = await environment.ExportHistoryAsync(instance.InstanceId, Ct).ConfigureAwait(true);

			Assert.Equal(WorkflowReplayOutcome.Replayed, new WorkflowReplayer(ReplayWorkflows.Register()).Replay(history).Outcome);
			Assert.Equal(WorkflowReplayOutcome.NonDeterministic, new WorkflowReplayer(ReplayWorkflows.Register(OrderChange.RemovedStep)).Replay(history).Outcome);
		}
	}

	private sealed class NeverReturningStep : StepDefinition
	{
		public override async Task<string?> Run(StepRunContext context, string? input)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, context.CancellationToken).ConfigureAwait(false);
			return null;
		}
	}
}
