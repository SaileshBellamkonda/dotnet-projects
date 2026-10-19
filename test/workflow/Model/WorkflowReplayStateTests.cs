// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowReplayState"/>'s history-accumulation rules — event de-duplication, the marker-event
/// transitions that derive <see cref="WorkflowReplayState.Status"/>, and the throw/no-throw partition on its
/// derived properties.
/// </summary>
public sealed class WorkflowReplayStateTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_DefaultsToNewEvent_PartitioningIntoEventsAndNewEvents()
	{
		WorkflowReplayState state = new();
		ExecutionStartedRecord started = new() { EventId = 1 };

		state.AddEvent(started);

		Assert.Same(started, Assert.Single(state.Events));
		Assert.Same(started, Assert.Single(state.NewEvents));
		Assert.Empty(state.PastEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_WithIsNewEventFalse_PartitionsIntoPastEvents()
	{
		WorkflowReplayState state = new();
		ExecutionStartedRecord started = new() { EventId = 1 };

		state.AddEvent(started, isNewEvent: false);

		Assert.Same(started, Assert.Single(state.Events));
		Assert.Same(started, Assert.Single(state.PastEvents));
		Assert.Empty(state.NewEvents);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_ReplaysSuppliedHistoryAsPastEvents()
	{
		ExecutionStartedRecord started = new() { EventId = 1, Name = "N" };
		StepScheduledRecord scheduled = new() { EventId = 2, Name = "Step" };

		WorkflowReplayState state = new([started, scheduled]);

		Assert.Equal(2, state.Events.Count);
		Assert.Equal(2, state.PastEvents.Count);
		Assert.Empty(state.NewEvents);
		Assert.Same(started, state.ExecutionStartedEvent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_ThrowsForNullHistory()
		=> Assert.Throws<ArgumentNullException>(() => new WorkflowReplayState(null!));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_ThrowsForNullEvent()
	{
		WorkflowReplayState state = new();

		Assert.Throws<ArgumentNullException>(() => state.AddEvent(null!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_DedupesRepeatedStepCompletedByEventId()
	{
		WorkflowReplayState state = new();
		StepCompletedRecord first = new() { EventId = 5, TaskScheduledId = 4, Result = "\"first\"" };
		StepCompletedRecord duplicate = new() { EventId = 5, TaskScheduledId = 4, Result = "\"duplicate\"" };

		state.AddEvent(first);
		state.AddEvent(duplicate);

		Assert.Same(first, Assert.Single(state.Events));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_DoesNotDedupeStepCompletedWithDifferentEventIds()
	{
		WorkflowReplayState state = new();

		state.AddEvent(new StepCompletedRecord { EventId = 5, TaskScheduledId = 4, Result = "\"a\"" });
		state.AddEvent(new StepCompletedRecord { EventId = 6, TaskScheduledId = 4, Result = "\"b\"" });

		Assert.Equal(2, state.Events.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_DoesNotDedupeNonStepCompletedEventsSharingAnEventId()
	{
		// The dedup rule is StepCompleted-specific; other event types reusing an id (which shouldn't normally
		// happen, but the dedup set is keyed off StepCompleted ids only) must still be recorded.
		WorkflowReplayState state = new();

		state.AddEvent(new StepCompletedRecord { EventId = 5, TaskScheduledId = 4, Result = "\"a\"" });
		state.AddEvent(new TimerFiredRecord { EventId = 5, TimerId = 1, FireAt = DateTime.UtcNow });

		Assert.Equal(2, state.Events.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_SetsExecutionStartedEvent()
	{
		WorkflowReplayState state = new();
		ExecutionStartedRecord started = new() { EventId = 1 };

		state.AddEvent(started);

		Assert.Same(started, state.ExecutionStartedEvent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_ThrowsWhenASecondExecutionStartedEventIsRecorded()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });

		Assert.Throws<InvalidOperationException>(() => state.AddEvent(new ExecutionStartedRecord { EventId = 2 }));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_SetsExecutionCompletedEventAndStatus()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });
		ExecutionCompletedRecord completed = new() { EventId = 2, Status = WorkflowStatus.Completed, Result = "\"ok\"" };

		state.AddEvent(completed);

		Assert.Same(completed, state.ExecutionCompletedEvent);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_DiscardsASecondExecutionCompletedEvent_WhenNotAContinueAsNewToTerminatedTransition()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });
		ExecutionCompletedRecord first = new() { EventId = 2, Status = WorkflowStatus.Completed };

		state.AddEvent(first);
		state.AddEvent(new ExecutionCompletedRecord { EventId = 3, Status = WorkflowStatus.Failed });

		Assert.Same(first, state.ExecutionCompletedEvent);
		Assert.Equal(WorkflowStatus.Completed, state.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_OverridesAContinueAsNewCompletionWithAForcefulTermination()
	{
		// Termination is forceful and takes priority even when the workflow had already planned to
		// continue-as-new — the race this guards is an explicit termination request arriving in the same turn
		// a continue-as-new was already decided.
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });
		state.AddEvent(new ContinueAsNewRecord { EventId = 2, Status = WorkflowStatus.ContinuedAsNew, Result = "\"next\"" });
		ExecutionCompletedRecord termination = new() { EventId = 3, Status = WorkflowStatus.Terminated };

		state.AddEvent(termination);

		Assert.Same(termination, state.ExecutionCompletedEvent);
		Assert.Equal(WorkflowStatus.Terminated, state.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_ExecutionSuspended_SetsStatusToSuspended()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });

		state.AddEvent(new ExecutionSuspendedRecord { EventId = 2 });

		Assert.Equal(WorkflowStatus.Suspended, state.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_ExecutionResumed_SetsStatusBackToRunning()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });
		state.AddEvent(new ExecutionSuspendedRecord { EventId = 2 });

		state.AddEvent(new ExecutionResumedRecord { EventId = 3 });

		Assert.Equal(WorkflowStatus.Running, state.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddEvent_ExecutionResumed_DoesNotReviveAnAlreadyCompletedExecution()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });
		state.AddEvent(new ExecutionCompletedRecord { EventId = 2, Status = WorkflowStatus.Completed });

		state.AddEvent(new ExecutionResumedRecord { EventId = 3 });

		Assert.Equal(WorkflowStatus.Completed, state.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsValid_IsTrueForEmptyHistory()
		=> Assert.True(new WorkflowReplayState().IsValid);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsValid_IsTrueForASingleTurnStartedEvent()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new TurnStartedRecord { EventId = 0 });

		Assert.True(state.IsValid);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsValid_IsTrueOnceAnExecutionStartedEventIsRecorded()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new TurnStartedRecord { EventId = 0 });
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });

		Assert.True(state.IsValid);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsValid_IsFalseForACorruptSingleEvent_ThatIsNeitherTurnStartedNorExecutionStarted()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new StepScheduledRecord { EventId = 0, Name = "Step" });

		Assert.False(state.IsValid);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsValid_IsFalseForMultipleEventsWithNoExecutionStarted()
	{
		WorkflowReplayState state = new();
		state.AddEvent(new TurnStartedRecord { EventId = 0 });
		state.AddEvent(new StepScheduledRecord { EventId = 1, Name = "Step" });

		Assert.False(state.IsValid);
	}

	[Theory]
	[MemberData(nameof(ThrowingAccessors))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Accessor_ThrowsBeforeAnExecutionStartedEventIsRecorded(Func<WorkflowReplayState, object?> accessor)
	{
		WorkflowReplayState state = new();

		Assert.Throws<InvalidOperationException>(() => accessor(state));
	}

	public static TheoryData<Func<WorkflowReplayState, object?>> ThrowingAccessors { get; } = new()
	{
		state => state.CreatedTime,
		state => state.Input,
		state => state.Name,
		state => state.Version,
		state => state.Status,
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Accessor_DoesNotThrowBeforeAnExecutionStartedEventIsRecorded_ForDefensivelyReadableProperties()
	{
		WorkflowReplayState state = new();

		Assert.Null(state.CompletedTime);
		Assert.Null(state.Output);
		Assert.Null(state.FailureDetails);
		Assert.Null(state.Tags);
		Assert.Null(state.Instance);
		Assert.Null(state.Parent);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Output_ReturnsOnlyTheResult_NeverConflatedWithFailureDetails()
	{
		// See WorkflowReplayState's remarks: Output and FailureDetails
		// are two separate, independently readable properties, never merged into one string.
		WorkflowReplayState state = new();
		state.AddEvent(new ExecutionStartedRecord { EventId = 1 });
		state.AddEvent(new ExecutionCompletedRecord
		{
			EventId = 2,
			Status = WorkflowStatus.Failed,
			FailureDetails = new FailureDetails("System.InvalidOperationException", "boom"),
		});

		Assert.Null(state.Output);
		Assert.NotNull(state.FailureDetails);
		Assert.Equal("System.InvalidOperationException", state.FailureDetails!.ErrorType);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Instance_And_Parent_And_Tags_ReadThroughToTheExecutionStartedEvent()
	{
		WorkflowInstanceId instanceId = new() { InstanceId = "i", ExecutionId = "e" };
		ParentWorkflowInfo parent = new() { TaskScheduleId = 1, Instance = new WorkflowInstanceId { InstanceId = "p", ExecutionId = "pe" } };
		Dictionary<string, string> tags = new() { ["env"] = "test" };
		WorkflowReplayState state = new();

		state.AddEvent(new ExecutionStartedRecord { EventId = 1, Instance = instanceId, Parent = parent, Tags = tags });

		Assert.Same(instanceId, state.Instance);
		Assert.Same(parent, state.Parent);
		Assert.Same(tags, state.Tags);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsHidden_ReadsThroughToTheExecutionStartedEvent(bool isHidden)
	{
		WorkflowReplayState state = new();

		state.AddEvent(new ExecutionStartedRecord { EventId = 1, IsHidden = isHidden });

		Assert.Equal(isHidden, state.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsHidden_BeforeAnExecutionStartedEventIsRecorded_IsFalse()
		=> Assert.False(new WorkflowReplayState().IsHidden);
}
