// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowDispatcherTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNew_ProducesNewExecutionSeedAndExactlyOneCheckpointCall()
	{
		// A single checkpoint per whole dispatched batch, not per generation — verified by asserting
		// the checkpoint recorder saw exactly one call even though the workflow continued-as-new.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, input) =>
		{
			if (input is null)
			{
				context.ContinueAsNew("carried-input");
			}

			return Task.FromResult<string?>("done");
		});

		CheckpointRecorder recorder = new();
		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, recorder).ConfigureAwait(true);

		Assert.Single(recorder.Requests);
		Assert.NotNull(request.NewExecution);
		Assert.Equal(WorkflowNewExecutionReason.ContinueAsNew, request.NewExecution!.Reason);
		Assert.NotEqual("exec-1", request.NewExecution.NewExecutionId);

		// ContinueAsNew's input is serialized like any other payload, so a plain string round-trips as a JSON string literal.
		ContinueAsNewRecord continueAsNew = Assert.IsType<ContinueAsNewRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ContinueAsNewRecord));
		Assert.Equal("\"carried-input\"", continueAsNew.Result);

		ExecutionStartedRecord seedStart = Assert.IsType<ExecutionStartedRecord>(request.NewExecution.SeedState.NewEvents[1]);
		Assert.Equal("\"carried-input\"", seedStart.Input);
		Assert.Equal(request.NewExecution.NewExecutionId, seedStart.Instance!.ExecutionId);
		Assert.IsType<TurnStartedRecord>(request.NewExecution.SeedState.NewEvents[0]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNewChainExceedingCap_FailsTheWorkflowInsteadOfLoopingForever()
	{
		// Without a cap this would spin forever; it must fail loudly and bounded instead.
		// With a cap of 1, exactly one transition (generation 1 -> generation 2) is allowed; generation 2's own
		// attempt at a second transition is rejected, so generation 2 itself ends Failed rather than continuing —
		// it is still the last generation created (a coherent, real execution whose first turn already failed),
		// not a generation that silently never existed.
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScriptedWorkflowDefinition definition = new((context, _) =>
		{
			context.ContinueAsNew(null);
			return Task.FromResult<string?>("unreachable");
		});

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new(
			"dispatcher",
			FetchOnce(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow")),
			recorder.Handle,
			CatalogFor(definition))
		{
			MaxContinueAsNewChainLength = 1,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		Assert.Single(recorder.Requests);
		Assert.NotNull(request.NewExecution);
		ExecutionCompletedRecord finalEvent = Assert.IsType<ExecutionCompletedRecord>(request.NewExecution!.SeedState.NewEvents[^1]);
		Assert.Equal(WorkflowStatus.Failed, finalEvent.Status);
		Assert.NotNull(finalEvent.FailureDetails);

		// The one transition that WAS allowed still shows up as a normal continue-as-new on the original execution.
		Assert.Contains(request.ReplayState.NewEvents, e => e is ContinueAsNewRecord);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ContinueAsNewChainCapFailure_EventIdDoesNotCollideWithTaskIdsFromEarlierTurns()
	{
		// Advisor should-verify: a chain-cap failure's EventId is assigned by the SAME per-execution, monotonically-
		// increasing nextTaskId counter used for every other action — reconstructed by replaying this execution's
		// own past history before any new action gets an id, so it can never collide with an id an earlier turn
		// already consumed. (A collision within a single turn is structurally impossible regardless: WorkflowReplayExecutor
		// only calls CompleteWorkflow once every open task has resolved, so a turn can never produce both a
		// fresh, unconfirmed schedule action and a completion action at once.) Proven with cap=0: the workflow
		// resumes past a step scheduled in an earlier turn (task id 0, already in PastEvents), then immediately
		// attempts continue-as-new, which the cap rejects on its very first attempt.
		CancellationToken ct = TestContext.Current.CancellationToken;
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState priorHistory = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new StepScheduledRecord { EventId = 0, Name = "A" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = priorHistory,
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "\"a-result\"" }, Instance = instance }],
		};

		ScriptedWorkflowDefinition definition = new(ScheduleThenContinueAsNew);

		CheckpointRecorder recorder = new();
		using WorkflowDispatcher dispatcher = new("dispatcher", FetchOnce(workItem), recorder.Handle, CatalogFor(definition))
		{
			MaxContinueAsNewChainLength = 0,
		};

		await dispatcher.StartAsync(ct).ConfigureAwait(true);
		WorkflowCheckpointRequest request = await recorder.FirstRequest.WaitAsync(_assertionTimeout, ct).ConfigureAwait(true);
		await dispatcher.StopAsync(forced: true, ct).ConfigureAwait(true);

		ExecutionCompletedRecord failure = Assert.IsType<ExecutionCompletedRecord>(Assert.Single(request.ReplayState.NewEvents, e => e is ExecutionCompletedRecord));
		Assert.Equal(WorkflowStatus.Failed, failure.Status);
		Assert.NotEqual(0, failure.EventId);
		Assert.DoesNotContain(request.ReplayState.PastEvents, e => e.EventId == failure.EventId);

		static async Task<string?> ScheduleThenContinueAsNew(WorkflowRunContext context, string? input)
		{
			await context.ScheduleStep<string>("A", null).ConfigureAwait(true);
			context.ContinueAsNew(null);
			return "unreachable";
		}
	}
}
