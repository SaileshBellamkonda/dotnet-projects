// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;

using D = GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines.DeadlineSourceState;

namespace GoldBull.OpsRotaPlus.Workflow.Deadlines;

/// <summary>
/// The rules of a deadline as a table: alert state, answer of the source, SLA target and time give the next action.
/// </summary>
/// <remarks>
/// All times are minutes after the alert was opened. Unless a case says otherwise the alert was acknowledged at 10, the
/// SLA target gives 100 minutes, so the table deadline is 100 and its warning point 75, the recheck interval is 5 and a
/// source is stale after 60 minutes without an answer.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeadlineEvaluationTests
{
	private const int ACKNOWLEDGED = 10;
	private const int RESOLVE_MINUTES = 100;

	private static readonly DateTime Opened = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	public static TheoryData<string> CaseNames => [.. Cases.Keys];

	private static Dictionary<string, Case> Cases => new(StringComparer.Ordinal)
	{
		// The table deadline: wait, warn once, restart.
		["table, long before the warning"] = new(20, DeadlineActionV1.Wait, 100, 25),
		["table, shortly before the warning"] = new(73, DeadlineActionV1.Wait, 100, 75),
		["table, at the warning point"] = new(75, DeadlineActionV1.Remind, 100, 80),
		["table, warned already"] = new(80, DeadlineActionV1.Wait, 100, 85) { WarnedFor = 100 },
		["table, shortly before the deadline"] = new(98, DeadlineActionV1.Wait, 100, 100) { WarnedFor = 100 },
		["table, deadline passed"] = new(100, DeadlineActionV1.Restart, 100, null) { WarnedFor = 100 },
		["table, deadline passed while no worker ran"] = new(150, DeadlineActionV1.Restart, 100, null),
		["table, warning point of the target"] = new(50, DeadlineActionV1.Remind, 100, 55) { WarnPercent = 50 },

		// One restart per deadline value, and none for an acknowledgement given after the deadline.
		["restarted for this deadline already"] = new(120, DeadlineActionV1.Wait, 100, 125) { WarnedFor = 100, BreachedFor = 100 },
		["acknowledged after the deadline"] = new(121, DeadlineActionV1.Remind, 100, 126) { Acknowledged = 120 },
		["acknowledged after the deadline, reminded"] = new(121, DeadlineActionV1.Wait, 100, 126) { Acknowledged = 120, WarnedFor = 100 },
		["acknowledged again after the restart"] = new(131, DeadlineActionV1.Wait, 100, 136) { Acknowledged = 130, WarnedFor = 100, BreachedFor = 100 },

		// The ticket wins over the table.
		["ticket later than the table"] = new(80, DeadlineActionV1.Wait, 200, 85) { Source = D.Found, TicketDeadline = 200 },
		["ticket earlier than the table"] = new(31, DeadlineActionV1.Remind, 40, 36) { Source = D.Found, TicketDeadline = 40 },
		["ticket without a time"] = new(75, DeadlineActionV1.Remind, 100, 80) { Source = D.Found },
		["no such ticket"] = new(20, DeadlineActionV1.Wait, 100, 25) { Source = D.NoSuchTicket },

		// Stop only when nothing can ever name a deadline.
		["no source or reference, no target"] = new(20, DeadlineActionV1.Stop, null, null) { HasTarget = false },
		["no such ticket, no target"] = new(20, DeadlineActionV1.Wait, null, 25) { Source = D.NoSuchTicket, HasTarget = false },
		["ticket without a time, no target"] = new(20, DeadlineActionV1.Wait, null, 25) { Source = D.Found, HasTarget = false },
		["resolved alert"] = new(150, DeadlineActionV1.Stop, null, null) { Status = AlertStatus.Resolved },
		["open alert"] = new(150, DeadlineActionV1.Stop, null, null) { Status = AlertStatus.Open },

		// A changed deadline is warned about and restarted for again.
		["extended after the warning"] = new(150, DeadlineActionV1.Remind, 200, 155) { Source = D.Found, TicketDeadline = 200, WarnedFor = 100 },
		["extended after the restart"] = new(210, DeadlineActionV1.Restart, 200, null) { Source = D.Found, TicketDeadline = 200, Acknowledged = 130, WarnedFor = 100, BreachedFor = 100 },
		["shortened to a time that passed"] = new(60, DeadlineActionV1.Restart, 50, null) { Source = D.Found, TicketDeadline = 50 },
		["shortened past the new warning point"] = new(65, DeadlineActionV1.Remind, 80, 70) { Source = D.Found, TicketDeadline = 80, WarnedFor = 100 },

		// On hold nothing is sent and nothing restarts.
		["on hold at the warning point"] = new(75, DeadlineActionV1.Wait, 100, 80) { Source = D.Found, OnHold = true },
		["on hold past the table deadline"] = new(150, DeadlineActionV1.Wait, 100, 155) { Source = D.Found, OnHold = true, HeldSince = 50, Answered = 145 },
		["on hold past the ticket deadline"] = new(150, DeadlineActionV1.Wait, 100, 155) { Source = D.Found, TicketDeadline = 100, OnHold = true },
		["released, the table deadline moved by the hold"] = new(80, DeadlineActionV1.Wait, 130, 85) { Source = D.Found, HeldSince = 50, Answered = 75 },

		// A source that does not answer never means that there is no deadline.
		["source down, last known ticket time"] = new(80, DeadlineActionV1.Wait, 200, 85) { Source = D.Unavailable, Known = 200, Answered = 70 },
		["source down, never answered, table row"] = new(20, DeadlineActionV1.Wait, 100, 25) { Source = D.Unavailable },
		["source never answered for an hour, table row"] = new(75, DeadlineActionV1.Remind, 100, 80) { Source = D.Unavailable, Stale = true },
		["source down, never answered, no table row"] = new(20, DeadlineActionV1.Wait, null, 25) { Source = D.Unavailable, HasTarget = false },
		["source never answered for an hour, no table row"] = new(70, DeadlineActionV1.Wait, null, 75) { Source = D.Unavailable, HasTarget = false, Stale = true },
		["source silent for an hour, ticket time ahead"] = new(80, DeadlineActionV1.Wait, 200, 85) { Source = D.Unavailable, Known = 200, Answered = 10, Stale = true },

		// A hold is honoured for an hour without an answer; the time the source confirmed still counts.
		["source down, hold still honoured"] = new(119, DeadlineActionV1.Wait, 100, 124) { Source = D.Unavailable, HeldSince = 50, Answered = 60 },
		["stale hold, table deadline"] = new(120, DeadlineActionV1.Restart, 110, null) { Source = D.Unavailable, HeldSince = 50, Answered = 60, Stale = true },
		["stale hold, ticket deadline"] = new(120, DeadlineActionV1.Restart, 100, null) { Source = D.Unavailable, Known = 100, HeldSince = 50, Answered = 60, Stale = true },
	};

	[Theory]
	[MemberData(nameof(CaseNames))]
	public void Evaluate_GivesTheActionAndTheTimeToWake(string name)
	{
		ArgumentNullException.ThrowIfNull(name);
		Case row = Cases[name];

		DeadlineEvaluation evaluation = DeadlineRules.Evaluate(row.Inputs());

		Assert.Equal(
			new DeadlineDecisionV1(row.Action, At(row.Deadline), At(row.WakeAt)),
			evaluation.Decision);
		Assert.Equal(row.Stale, evaluation.SourceStale);
	}

	[Fact]
	public void Evaluate_AHoldThatBegins_IsStoredWithTheTimeOfTheAnswer()
	{
		AlertDeadline stored = Evaluate(new Case(80) { Source = D.Found, OnHold = true }).Deadline;

		Assert.Equal(
			new AlertDeadline { ResolveBy = At(100), Origin = AlertDeadlineOrigin.SlaTarget, OnHoldSince = At(80), SourceAnsweredAt = At(80) },
			stored);
	}

	[Fact]
	public void Evaluate_AHoldThatGoesOn_KeepsSinceWhen()
	{
		AlertDeadline stored = Evaluate(new Case(80) { Source = D.Found, TicketDeadline = 200, OnHold = true, HeldSince = 50, Answered = 75 }).Deadline;

		Assert.Equal(
			new AlertDeadline { ResolveBy = At(200), Origin = AlertDeadlineOrigin.Ticket, OnHoldSince = At(50), SourceAnsweredAt = At(80) },
			stored);
	}

	[Theory]
	[InlineData(nameof(D.Found))]
	[InlineData(nameof(D.NoSuchTicket))]
	public void Evaluate_AHoldThatEnds_IsAddedToTheHeldTime(string answer)
	{
		AlertDeadline stored = Evaluate(new Case(80) { Source = Enum.Parse<D>(answer), HeldSince = 50, Answered = 75, HeldSeconds = 60 }).Deadline;

		Assert.Equal((null, 1860L, At(80)), (stored.OnHoldSince, stored.HeldSeconds, stored.SourceAnsweredAt));
		Assert.Equal(At(131), stored.ResolveBy);
	}

	[Fact]
	public void Evaluate_SourceDown_KeepsTheStoredState()
	{
		Case row = new(80) { Source = D.Unavailable, Known = 200, HeldSince = 50, Answered = 70, HeldSeconds = 60 };

		AlertDeadline stored = Evaluate(row).Deadline;

		Assert.Equal(row.Inputs().Alert.Deadline, stored);
	}

	[Fact]
	public void Evaluate_AStaleHold_EndsAtTheLastAnswer()
	{
		AlertDeadline stored = Evaluate(new Case(120) { Source = D.Unavailable, HeldSince = 50, Answered = 60 }).Deadline;

		Assert.Equal((null, 600L, At(60), At(110)), (stored.OnHoldSince, stored.HeldSeconds, stored.SourceAnsweredAt, stored.ResolveBy));
	}

	[Fact]
	public void Evaluate_WithoutADeadline_StoresNoneAndNoOrigin()
	{
		AlertDeadline stored = Evaluate(new Case(20) { Source = D.NoSuchTicket, HasTarget = false }).Deadline;

		Assert.Equal((null, null), (stored.ResolveBy, stored.Origin));
	}

	// The store keeps a mark to the microsecond, and a ticket system may answer finer times.
	[Fact]
	public void Evaluate_AMarkEqualToTheMicrosecond_IsTheSameDeadline()
	{
		Case row = new(80) { Source = D.Found, TicketDeadline = 100, WarnedFor = 100 };
		DeadlineInputs inputs = row.Inputs();
		AlertTicketDeadline finer = inputs.Source.Ticket! with { ResolveBy = At(100)!.Value.AddTicks(5) };

		DeadlineEvaluation evaluation = DeadlineRules.Evaluate(inputs with { Source = new DeadlineSourceAnswer(D.Found, finer) });

		Assert.Equal(DeadlineActionV1.Wait, evaluation.Decision.Action);
	}

	private static DeadlineEvaluation Evaluate(Case row) => DeadlineRules.Evaluate(row.Inputs());

	private static DateTime? At(int? minutes) => minutes is { } value ? Opened.AddMinutes(value) : null;

	// One row of the table. Times are minutes after the alert was opened.
	private sealed record Case(int Now, DeadlineActionV1 Action = DeadlineActionV1.Wait, int? Deadline = null, int? WakeAt = null)
	{
		public AlertStatus Status { get; init; } = AlertStatus.Acknowledged;

		public int Acknowledged { get; init; } = ACKNOWLEDGED;

		public D Source { get; init; } = D.NotAsked;

		public int? TicketDeadline { get; init; }

		public bool OnHold { get; init; }

		public bool HasTarget { get; init; } = true;

		public int? WarnPercent { get; init; }

		/// <summary>Gets the ticket time that an earlier evaluation stored.</summary>
		public int? Known { get; init; }

		public int? HeldSince { get; init; }

		public long HeldSeconds { get; init; }

		public int? Answered { get; init; }

		public int? WarnedFor { get; init; }

		public int? BreachedFor { get; init; }

		public bool Stale { get; init; }

		public DeadlineInputs Inputs()
		{
			Alert alert = new()
			{
				Id = Guid.Parse("00000000-0000-0000-0000-000000000001"),
				AssignmentGroupId = Guid.Parse("00000000-0000-0000-0000-0000000000a0"),
				DedupKey = "disk-full",
				Status = Status,
				RunNumber = 1,
				Severity = AlertSeverity.High,
				Data = new JsonObject(),
				TicketReference = Source == D.NotAsked ? null : "INC-1",
				OpenedAt = Opened,
				AcknowledgedAt = At(Acknowledged),
				Deadline = new AlertDeadline
				{
					ResolveBy = At(Known),
					Origin = Known is null ? null : AlertDeadlineOrigin.Ticket,
					OnHoldSince = At(HeldSince),
					HeldSeconds = HeldSeconds,
					SourceAnsweredAt = At(Answered),
				},
				DeadlineWarnedFor = At(WarnedFor),
				DeadlineBreachedFor = At(BreachedFor),
			};
			SlaTarget target = new()
			{
				Id = Guid.Parse("00000000-0000-0000-0000-0000000000d0"),
				AssignmentGroupId = alert.AssignmentGroupId,
				Severity = alert.Severity,
				ResolveMinutes = RESOLVE_MINUTES,
				WarnPercent = WarnPercent,
				IsActive = true,
				CreatedAt = Opened,
				UpdatedAt = Opened,
			};
			AlertTicketDeadline? ticket = Source == D.Found ? new AlertTicketDeadline { ResolveBy = At(TicketDeadline), OnHold = OnHold } : null;

			return new DeadlineInputs(alert, new DeadlineSourceAnswer(Source, ticket), HasTarget ? target : null, new OpsRotaPlusStepsOptions(), At(Now)!.Value);
		}
	}
}
