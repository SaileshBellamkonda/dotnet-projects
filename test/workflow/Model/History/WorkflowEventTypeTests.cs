// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Pins <see cref="WorkflowEventType"/>'s member set and order: every value is the discriminator
/// persisted in a serialized <see cref="WorkflowEvent"/>'s <c>eventType</c> JSON field, including the class-less
/// <see cref="WorkflowEventType.ExecutionFailed"/>. This test must survive the move of the production path onto the
/// engine unmodified.
/// </summary>
public sealed class WorkflowEventTypeTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MemberNames_AreExactlyThePinnedSet()
	{
		string[] expected =
		[
			"ExecutionStarted", "ExecutionCompleted", "ExecutionFailed", "ExecutionTerminated", "StepScheduled",
			"StepCompleted", "StepFailed", "SubWorkflowCreated", "SubWorkflowCompleted",
			"SubWorkflowFailed", "TimerCreated", "TimerFired", "TurnStarted",
			"TurnCompleted", "EventSent", "EventRaised", "ContinueAsNew",
			"ExecutionSuspended", "ExecutionResumed", "ExecutionRewound",
			"EntityCallScheduled", "EntityCallCompleted", "EntityCallFailed",
			"EntityLockRequested", "EntityLockGranted", "EntityLockReleased", "EntityLockForceReleased",
			"VersionRecorded",
			"ApprovalRequested", "ApprovalResolved", "ApprovalCanceled",
			"ExecutionRerun",
		];

		Assert.Equal(expected, Enum.GetNames<WorkflowEventType>());
	}
}
