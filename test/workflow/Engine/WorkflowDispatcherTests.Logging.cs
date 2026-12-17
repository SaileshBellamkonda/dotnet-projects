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
	public async Task Dispatch_NewInstanceCompletes_LogsTurnStartedAndCompleted_UnderACorrelationScope()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("done"));
		WorkflowWorkItem workItem = NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow");

		await RunSingleBatchAsync(workItem, definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1202 && e.Message.Contains("TestWorkflow", StringComparison.Ordinal));
		Assert.Contains(logger.Entries, e => e.EventId.Id == 1203 && e.Message.Contains("completed", StringComparison.Ordinal));

		// Every entry above was written while the scope DispatchScope pushes was active — the whole point of
		// pushing {InstanceId, ExecutionId} once per batch rather than threading the ids through every call site.
		// A brand-new instance's claim carries no confirmed ExecutionId of its own yet (that only exists inside
		// the ExecutionStarted record its NewMessages carry), so the scope's value is whatever the work item
		// itself reports — asserted against that field directly rather than the "exec-1" the history event uses.
		IReadOnlyDictionary<string, object?> scope = Assert.Single(logger.Scopes);
		Assert.Equal("inst-1", scope["InstanceId"]);
		Assert.Equal(workItem.ExecutionId, scope["ExecutionId"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_WorkflowBodyThrows_LogsTurnFailed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();

		// Task.FromException, not a synchronous throw: the executor only converts an already-faulted body Task
		// into a Failed completion (WorkflowReplayExecutor.Execute's IsFaulted branch) — a throw that escapes
		// Execute() synchronously instead propagates out of the dispatcher entirely and is never checkpointed.
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromException<string?>(new InvalidOperationException("boom")));

		await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1204 && e.Level == LogLevel.Warning);
		Assert.Contains(logger.Entries, e => e.EventId.Id == 1203 && e.Message.Contains("failed", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_CorruptedHistory_LogsBatchDiscarded()
	{
		// Same DR-1 scenario as CorruptedHistory_AcksWithEmptyCheckpointRatherThanThrowing — the workflow body
		// never runs, so this is the only path that can reach WorkflowBatchDiscarded rather than a turn outcome.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		WorkflowReplayState corrupted = new([new StepCompletedRecord { EventId = 0, TaskScheduledId = 0 }]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = corrupted,
			NewMessages = [new WorkflowMessage { Event = new StepCompletedRecord { EventId = -1, TaskScheduledId = 0 }, Instance = new WorkflowInstanceId { InstanceId = "inst-1" } }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => throw new InvalidOperationException("must not run"));

		await RunSingleBatchAsync(workItem, definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1205);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_RewindAtTerminalInstance_LogsTurnRewound()
	{
		// Same scenario as RewindAloneAtTerminalInstance_IsNotDropped — a rewind's own branch checkpoints and
		// returns before the per-generation loop, so it needs its own log assertion rather than sharing 1203/1204.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		WorkflowInstanceId instance = new() { InstanceId = "inst-1", ExecutionId = "exec-1" };
		WorkflowReplayState terminalState = new(
		[
			new ExecutionStartedRecord { EventId = -1, Name = "TestWorkflow", Instance = instance },
			new ExecutionCompletedRecord { EventId = 1, Status = WorkflowStatus.Completed, Result = "\"done\"" },
		]);
		WorkflowWorkItem workItem = new()
		{
			InstanceId = "inst-1",
			ReplayState = terminalState,
			NewMessages = [new WorkflowMessage { Event = new ExecutionRewoundRecord { EventId = -1, Reason = "retry" }, Instance = instance }],
		};
		ScriptedWorkflowDefinition definition = new((_, _) => Task.FromResult<string?>("re-completed"));

		await RunSingleBatchAsync(workItem, definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Contains(logger.Entries, e => e.EventId.Id == 1206 && e.Message.Contains("TestWorkflow", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispatch_GetStatusThrows_TurnStillCheckpoints()
	{
		// A throwing custom-status hook is a workflow-author bug in an optional, non-deterministic callback -- it
		// must not fail the whole turn the way an unhandled exception from the body itself would.
		CancellationToken ct = TestContext.Current.CancellationToken;
		CapturingLogger logger = new();
		ScriptedWorkflowDefinition definition = new(
			(_, _) => Task.FromResult<string?>("done"),
			getStatus: () => throw new InvalidOperationException("status hook boom"));

		WorkflowCheckpointRequest request = await RunSingleBatchAsync(NewInstanceWorkItem("inst-1", "exec-1", "TestWorkflow"), definition, ct, logger: logger).ConfigureAwait(true);

		Assert.Null(request.CustomStatus);
		Assert.Contains(logger.Entries, e => e.EventId.Id == 1207 && e.Level == LogLevel.Warning);
	}
}
