// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The rates of step limits.</content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <summary>
	/// Gives a step the start time its rate allows. Start times are reserved only up to
	/// <see cref="WorkflowLimitConstants.RateHorizon"/> ahead, so that a changed limit or a step of a higher level does
	/// not stand behind a long chain of them. The caller holds the lock of the database.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the step has a start time or its limit has no rate; <see langword="false"/> when it
	/// has to wait, with the time to look again noted on the rate.
	/// </returns>
	private static bool TryReserveStart(InMemoryHub hub, InMemoryStepMessage step, WorkflowLimitDefinition definition, DateTime now)
	{
		// A step that already has a start time it has reached used its token then.
		if (definition.RatePermits is not int permits || definition.RatePeriod is not TimeSpan period || step.RateStartAt <= now)
		{
			return true;
		}

		TimeSpan interval = period / permits;
		(string, string?) key = (definition.Name, step.LimitKey);
		InMemoryRate rate = hub.Rates.GetValueOrDefault(key) ?? new InMemoryRate();

		DateTime dueAt = step.AvailableAt > now ? step.AvailableAt : now;
		DateTime nextTokenAt = rate.NextTokenAt > dueAt ? rate.NextTokenAt : dueAt;
		TimeSpan ahead = nextTokenAt - dueAt;
		TimeSpan allowance = BurstAllowance(definition, interval);
		DateTime startAt = ahead > allowance ? dueAt + (ahead - allowance) : dueAt;

		hub.Rates[key] = rate;
		if (startAt - now > WorkflowLimitConstants.RateHorizon)
		{
			DateTime wakeAt = startAt - WorkflowLimitConstants.RateHorizon;
			rate.WakeAt = rate.WakeAt < wakeAt ? rate.WakeAt : wakeAt;
			return false;
		}

		rate.NextTokenAt = Later(nextTokenAt, interval);
		step.RateStartAt = startAt;
		step.RateInterval = interval;
		return true;
	}

	/// <summary>
	/// Takes back the start times that are still ahead, before the steps that hold them are judged again, and holds no
	/// key back for longer than the rate its limit has now would.
	/// </summary>
	private static void ReleaseReservedStarts(InMemoryHub hub, DateTime now)
	{
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => step.LockToken is null && step.RateStartAt > now))
		{
			if (hub.Rates.TryGetValue((step.LimitName!, step.LimitKey), out InMemoryRate? rate))
			{
				rate.NextTokenAt -= step.RateInterval;
			}

			step.RateStartAt = null;
		}

		foreach (((string name, _), InMemoryRate rate) in hub.Rates)
		{
			if (hub.Limits.TryGetValue(name, out WorkflowLimitDefinition? definition)
				&& definition.RatePermits is int permits && definition.RatePeriod is TimeSpan period)
			{
				TimeSpan interval = period / permits;
				DateTime latest = Later(Later(now, BurstAllowance(definition, interval)), interval);
				rate.NextTokenAt = rate.NextTokenAt < latest ? rate.NextTokenAt : latest;
			}
		}
	}

	/// <summary>Drops the rates that hold nothing back any more, so that keys no longer used do not add up.</summary>
	private static void RemoveIdleRates(InMemoryHub hub, DateTime now)
	{
		foreach (((string Name, string? Key) key, InMemoryRate rate) in hub.Rates)
		{
			if (rate.WakeAt is null && rate.NextTokenAt <= now)
			{
				hub.Rates.Remove(key);
			}
		}
	}

	/// <summary>Gets how far ahead of the theoretical time of its rate a step may start.</summary>
	private static TimeSpan BurstAllowance(WorkflowLimitDefinition definition, TimeSpan interval)
		=> TimeSpan.FromTicks((long)Math.Min(interval.Ticks * (double)(definition.Burst - 1), DateTime.MaxValue.Ticks));

	/// <summary>Adds to a time, stopping at the last one there is, which a rate of a very long period would pass.</summary>
	private static DateTime Later(DateTime instant, TimeSpan by) => DateTime.MaxValue - instant > by ? instant + by : DateTime.MaxValue;
}
