// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Exercises <see cref="WorkflowEvent"/>'s base contract through a minimal test-only concrete subtype — the real
/// 21 concrete events are covered by <c>WorkflowEventRecordsTests</c>, so this class only needs to prove the
/// shared base shape every one of them inherits.
/// </summary>
public sealed class WorkflowEventTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_SetsTimestampToApproximatelyUtcNow()
	{
		DateTime before = DateTime.UtcNow;

		TestWorkflowEvent workflowEvent = new() { EventId = 1 };

		DateTime after = DateTime.UtcNow;
		Assert.InRange(workflowEvent.Timestamp, before, after);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_DefaultsIsPlayedToFalse()
	{
		TestWorkflowEvent workflowEvent = new() { EventId = 1 };

		Assert.False(workflowEvent.IsPlayed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EventId_IsSetFromRequiredInitializer()
	{
		TestWorkflowEvent workflowEvent = new() { EventId = 42 };

		Assert.Equal(42, workflowEvent.EventId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsPlayed_CanBeSetAfterConstruction()
	{
		TestWorkflowEvent workflowEvent = new() { EventId = 1 };

		workflowEvent.IsPlayed = true;

		Assert.True(workflowEvent.IsPlayed);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EventType_DispatchesToTheConcreteOverride()
	{
		TestWorkflowEvent workflowEvent = new() { EventId = 1 };

		Assert.Equal(WorkflowEventType.TurnStarted, workflowEvent.EventType);
	}

	private sealed class TestWorkflowEvent : WorkflowEvent
	{
		public override WorkflowEventType EventType => WorkflowEventType.TurnStarted;
	}
}
