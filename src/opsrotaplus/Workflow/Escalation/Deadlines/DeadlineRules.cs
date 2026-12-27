// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.Escalation.Deadlines;

/// <summary>
/// Decides what to do about the deadline of an acknowledged alert, from its inputs alone.
/// </summary>
/// <remarks>
/// The deadline of the ticket wins over the SLA target. A source that does not answer keeps the last known ticket time
/// and hold, and never means that there is no deadline. Each deadline value is warned about once and reopens the alert
/// once; an acknowledgement given after it reopens nothing.
/// </remarks>
internal static class DeadlineRules
{
	/// <summary>Evaluates the deadline of an alert.</summary>
	/// <param name="inputs">The alert, the answer of the source, the SLA target, the options and the time.</param>
	/// <returns>The decision and the state to store.</returns>
	public static DeadlineEvaluation Evaluate(DeadlineInputs inputs)
	{
		(Alert alert, DeadlineSourceAnswer source, SlaTarget? target, OpsRotaPlusStepsOptions options, DateTime now) = inputs;
		AlertDeadline stored = alert.Deadline;

		if (alert.Status != AlertStatus.Acknowledged)
		{
			return new DeadlineEvaluation(new DeadlineDecisionV1(DeadlineActionV1.Stop, null, null), stored, SourceStale: false);
		}

		bool unavailable = source.State == DeadlineSourceState.Unavailable;
		bool stale = unavailable && now - (stored.SourceAnsweredAt ?? alert.AcknowledgedAt ?? alert.OpenedAt) >= options.SlaSourceStaleAfter;
		AlertDeadline state = Hold(stored, source, stale, now);

		DateTime? ticket = source.State == DeadlineSourceState.Found ? Stored(source.Ticket?.ResolveBy)
			: unavailable && stored.Origin == AlertDeadlineOrigin.Ticket ? stored.ResolveBy
			: null;
		DateTime? table = target is null ? null : alert.OpenedAt.AddMinutes(target.ResolveMinutes).AddSeconds(state.HeldSeconds);
		DateTime? resolveBy = ticket ?? table;
		state = state with
		{
			ResolveBy = resolveBy,
			Origin = ticket is not null ? AlertDeadlineOrigin.Ticket : table is not null ? AlertDeadlineOrigin.SlaTarget : null,
		};

		return new DeadlineEvaluation(Decide(alert, source, state, target?.WarnPercent ?? options.SlaWarnPercent, now, now + options.SlaRecheckInterval), state, stale);
	}

	// The hold and the time of the last answer. A stale hold ends at the last answer, which is as far as it is known.
	private static AlertDeadline Hold(AlertDeadline stored, DeadlineSourceAnswer source, bool stale, DateTime now)
	{
		bool unavailable = source.State == DeadlineSourceState.Unavailable;
		bool answered = source.State is DeadlineSourceState.Found or DeadlineSourceState.NoSuchTicket;
		AlertDeadline state = answered ? stored with { SourceAnsweredAt = now } : stored;

		if (source.State == DeadlineSourceState.Found && source.Ticket is { OnHold: true })
		{
			return state with { OnHoldSince = state.OnHoldSince ?? now };
		}

		if (state.OnHoldSince is not { } since || (unavailable && !stale))
		{
			return state;
		}

		DateTime until = stale ? stored.SourceAnsweredAt ?? since : now;
		long seconds = Math.Max(0, (long)(until - since).TotalSeconds);
		return state with { OnHoldSince = null, HeldSeconds = state.HeldSeconds + seconds };
	}

	private static DeadlineDecisionV1 Decide(Alert alert, DeadlineSourceAnswer source, AlertDeadline state, int warnPercent, DateTime now, DateTime recheck)
	{
		if (state.ResolveBy is not { } deadline)
		{
			// Without a source to ask and without a table row nothing can ever name a deadline.
			return source.State == DeadlineSourceState.NotAsked
				? new DeadlineDecisionV1(DeadlineActionV1.Stop, null, null)
				: new DeadlineDecisionV1(DeadlineActionV1.Wait, null, recheck);
		}

		if (state.OnHoldSince is not null)
		{
			return new DeadlineDecisionV1(DeadlineActionV1.Wait, deadline, recheck);
		}

		bool warned = alert.DeadlineWarnedFor == deadline;

		if (now >= deadline)
		{
			bool late = alert.AcknowledgedAt >= deadline;

			if (!late && alert.DeadlineBreachedFor != deadline)
			{
				return new DeadlineDecisionV1(DeadlineActionV1.Restart, deadline, null);
			}

			return new DeadlineDecisionV1(late && !warned ? DeadlineActionV1.Remind : DeadlineActionV1.Wait, deadline, recheck);
		}

		DateTime warnAt = alert.OpenedAt + new TimeSpan((deadline - alert.OpenedAt).Ticks / 100 * warnPercent);

		if (now >= warnAt && !warned)
		{
			return new DeadlineDecisionV1(DeadlineActionV1.Remind, deadline, Earlier(deadline, recheck));
		}

		return new DeadlineDecisionV1(DeadlineActionV1.Wait, deadline, Earlier(warned ? deadline : warnAt, recheck));
	}

	private static DateTime Earlier(DateTime first, DateTime second) => first < second ? first : second;

	// A ticket time as the store keeps it, in UTC and to the microsecond, so that it equals the stored marks.
	private static DateTime? Stored(DateTime? time)
	{
		if (time is not { } value)
		{
			return null;
		}

		DateTime utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
		return utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMicrosecond));
	}
}
