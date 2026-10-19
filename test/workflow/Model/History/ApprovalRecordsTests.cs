// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves the three approval records survive the serializer history is stored with, read back through the
/// <see cref="WorkflowEvent"/> base the way a persisted row is.
/// </summary>
public sealed class ApprovalRecordsTests
{
	private static readonly DateTime _expiresAt = new(2026, 1, 3, 3, 4, 5, DateTimeKind.Utc);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_ApprovalRequested_KeepsEveryField()
	{
		ApprovalRequestedRecord requested = new()
		{
			EventId = 2,
			ApprovalId = "approval-1",
			GroupName = "operations",
			Description = "Restart the core router",
			Timeout = TimeSpan.FromDays(2),
			ExpiresAt = _expiresAt,
		};

		ApprovalRequestedRecord read = RoundTrip(requested);

		Assert.Equal(2, read.EventId);
		Assert.Equal("approval-1", read.ApprovalId);
		Assert.Equal("operations", read.GroupName);
		Assert.Equal("Restart the core router", read.Description);
		Assert.Equal(TimeSpan.FromDays(2), read.Timeout);
		Assert.Equal(_expiresAt, read.ExpiresAt);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_ApprovalResolved_KeepsEveryField()
	{
		ApprovalResolvedRecord resolved = new()
		{
			EventId = -1,
			TaskScheduledId = 2,
			ApprovalId = "approval-1",
			Decision = ApprovalDecision.Deny,
			Reason = "not during business hours",
			DecidedBy = "approver",
		};

		ApprovalResolvedRecord read = RoundTrip(resolved);

		Assert.Equal(2, read.TaskScheduledId);
		Assert.Equal("approval-1", read.ApprovalId);
		Assert.Equal(ApprovalDecision.Deny, read.Decision);
		Assert.Equal("not during business hours", read.Reason);
		Assert.Equal("approver", read.DecidedBy);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_ApprovalCanceled_KeepsEveryField()
	{
		ApprovalCanceledRecord canceled = new() { EventId = 3, TaskScheduledId = 2, ApprovalId = "approval-1" };

		ApprovalCanceledRecord read = RoundTrip(canceled);

		Assert.Equal(3, read.EventId);
		Assert.Equal(2, read.TaskScheduledId);
		Assert.Equal("approval-1", read.ApprovalId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_AnApprovalResolvedWithoutADecision_Throws()
		=> Assert.Throws<JsonException>(() => JsonPayloadSerializer.Default.Deserialize(
			"""{"eventType":"ApprovalResolved","eventId":-1,"taskScheduledId":2,"approvalId":"approval-1"}""",
			typeof(WorkflowEvent)));

	private static TRecord RoundTrip<TRecord>(TRecord record)
		where TRecord : WorkflowEvent
		=> Assert.IsType<TRecord>(JsonPayloadSerializer.Default.Deserialize(JsonPayloadSerializer.Default.Serialize(record), typeof(WorkflowEvent)));
}
