// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="CleanupWorkflowV2"/>'s telemetry is replay-safe: its <c>_metrics</c> field is bound once,
/// permanently, to the process-wide <see cref="WorkflowEngineMeter.Instance"/> (not a per-test meter this class
/// could substitute), so every test here listens to that real meter directly, filtered to the two instruments
/// this workflow ever touches.
/// </summary>
/// <remarks>
/// Driven through <see cref="WorkflowReplayExecutor"/> across multiple hand-built turns, mirroring how
/// <c>WorkflowDispatcher</c> actually replays one: each turn's <see cref="WorkflowReplayState"/> carries the
/// prior turn's full history as <see cref="WorkflowReplayState.PastEvents"/> and exactly the one event that
/// turn newly delivers as <see cref="WorkflowReplayState.NewEvents"/> — the only way <see cref="WorkflowRunContext.IsReplaying"/>
/// genuinely differs between "resolving an already-recorded step" and "resolving one for the first time."
/// </remarks>
public sealed class CleanupWorkflowV2Tests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "cleanup-1", ExecutionId = "exec-1" };
	private static readonly JsonPayloadSerializer _serializer = new();
	private static readonly DateTime _turnStartedAt = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MultipleTurns_RecordsStartAndPurgedMetricsExactlyOncePerEvent_NotOncePerReplay()
	{
		using MeasurementRecorder recorder = new();
		string input = SerializedInput();

		// Turn 1: genuinely new -- suspends awaiting iteration 0's purge step.
		WorkflowReplayState state1 = new();
		state1.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = _turnStartedAt });
		state1.AddEvent(new ExecutionStartedRecord { EventId = -1, Instance = _instance, Input = input });
		IReadOnlyList<WorkflowAction> actions1 = new WorkflowReplayExecutor(state1, new CleanupWorkflowV2()).Execute();
		Assert.Equal("Workflow/Purge", Assert.IsType<ScheduleStepAction>(Assert.Single(actions1)).Name);

		// Turn 2: replays turn 1's history, then resolves iteration 0's purge (count 3) for the first time and
		// suspends awaiting iteration 1's.
		WorkflowReplayState state2 = new(
		[
			new TurnStartedRecord { EventId = -1, Timestamp = _turnStartedAt },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance, Input = input },
			new StepScheduledRecord { EventId = 0, Name = "Workflow/Purge", Version = "V1" },
		]);
		state2.AddEvent(new StepCompletedRecord { EventId = -1, TaskScheduledId = 0, Result = "3" });
		IReadOnlyList<WorkflowAction> actions2 = new WorkflowReplayExecutor(state2, new CleanupWorkflowV2()).Execute();
		Assert.Equal("Workflow/Purge", Assert.IsType<ScheduleStepAction>(Assert.Single(actions2)).Name);

		// Turn 3: replays iteration 0's ALREADY-RESOLVED purge count again (the case that used to double-count),
		// then resolves iteration 1's purge (count 5) for the first time.
		WorkflowReplayState state3 = new(
		[
			new TurnStartedRecord { EventId = -1, Timestamp = _turnStartedAt },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance, Input = input },
			new StepScheduledRecord { EventId = 0, Name = "Workflow/Purge", Version = "V1" },
			new StepCompletedRecord { EventId = 1, TaskScheduledId = 0, Result = "3" },
			new StepScheduledRecord { EventId = 1, Name = "Workflow/Purge", Version = "V1" },
		]);
		state3.AddEvent(new StepCompletedRecord { EventId = -1, TaskScheduledId = 1, Result = "5" });
		IReadOnlyList<WorkflowAction> actions3 = new WorkflowReplayExecutor(state3, new CleanupWorkflowV2()).Execute();
		Assert.Equal("Workflow/Purge", Assert.IsType<ScheduleStepAction>(Assert.Single(actions3)).Name);

		// CleanupStarted() must have fired exactly once across all three turns -- an unguarded call would fire on
		// every turn's replay of ExecutionStarted, drifting the active gauge upward by one per suspended turn.
		Assert.Equal([1], recorder.Values("workflow.cleanup.active"));

		// RecordCleanupPurged() must have fired exactly once per genuinely-resolved iteration -- an unguarded call
		// would re-record iteration 0's already-counted value again on turn 3's replay.
		Assert.Equal([3, 5], recorder.Values("workflow.cleanup.purged_entries"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StepFailure_IsSwallowed_LoopContinuesToTheNextIteration()
	{
		using MeasurementRecorder recorder = new();
		string input = SerializedInput();

		WorkflowReplayState state1 = new();
		state1.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = _turnStartedAt });
		state1.AddEvent(new ExecutionStartedRecord { EventId = -1, Instance = _instance, Input = input });
		_ = new WorkflowReplayExecutor(state1, new CleanupWorkflowV2()).Execute();

		// Iteration 0's purge step fails, declared rather than thrown -- exactly the shape StepFailedException
		// carries. catch (StepFailedException) must swallow it and let the loop reach iteration 1.
		WorkflowReplayState state2 = new(
		[
			new TurnStartedRecord { EventId = -1, Timestamp = _turnStartedAt },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance, Input = input },
			new StepScheduledRecord { EventId = 0, Name = "Workflow/Purge", Version = "V1" },
		]);
		state2.AddEvent(new StepFailedRecord
		{
			EventId = -1,
			TaskScheduledId = 0,
			Reason = "storage unreachable",
			FailureDetails = new FailureDetails("System.TimeoutException", "storage unreachable"),
		});
		IReadOnlyList<WorkflowAction> actions2 = new WorkflowReplayExecutor(state2, new CleanupWorkflowV2()).Execute();

		// Forward progress, not a workflow-level failure: iteration 1 was reached and scheduled its own step.
		Assert.DoesNotContain(actions2, action => action is CompleteWorkflowAction);
		ScheduleStepAction next = Assert.IsType<ScheduleStepAction>(Assert.Single(actions2));
		Assert.Equal("Workflow/Purge", next.Name);

		// The swallowed failure still records its (zero) purge count, matching pre-fix behavior for this part.
		Assert.Equal([0], recorder.Values("workflow.cleanup.purged_entries"));
	}

	private static string SerializedInput() => _serializer.Serialize(new CleanupWorkflowV2Input
	{
		Cursor = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
		MaxAge = "P1D",
		Frequency = "P1D",
		Limit = 50,
	})!;

	/// <summary>Records every measurement <see cref="WorkflowEngineMeter.Instance"/> publishes while active, filtered by instrument name on read.</summary>
	private sealed class MeasurementRecorder : IDisposable
	{
		private readonly MeterListener _listener;
		private readonly List<(string Name, double Value)> _measurements = [];
		private readonly Lock _gate = new();
		private bool _disposed;

		public MeasurementRecorder()
		{
			_listener = new MeterListener
			{
				InstrumentPublished = (instrument, publishingListener) =>
				{
					if (ReferenceEquals(instrument.Meter, WorkflowEngineMeter.Instance))
					{
						publishingListener.EnableMeasurementEvents(instrument);
					}
				},
			};

			_listener.SetMeasurementEventCallback<long>((instrument, value, _, _) => Record(instrument.Name, value));
			_listener.SetMeasurementEventCallback<double>((instrument, value, _, _) => Record(instrument.Name, value));
			_listener.Start();
		}

		public IReadOnlyList<double> Values(string instrument)
		{
			lock (_gate)
			{
				return [.. _measurements.Where(m => string.Equals(m.Name, instrument, StringComparison.Ordinal)).Select(m => m.Value)];
			}
		}

		private void Record(string name, double value)
		{
			lock (_gate)
			{
				_measurements.Add((name, value));
			}
		}

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			_listener.Dispose();
		}
	}
}
