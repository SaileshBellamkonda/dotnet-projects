// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>
/// The tags of weighted order between fairness keys. A step takes the smallest tag of its level that is ready or admitted
/// next, and a step of a heavier key gets tags that lie closer together. No virtual time is stored: every clock is read
/// from the tags of the queued steps, so a purged backlog leaves neither debt nor credit behind.
/// </content>
internal sealed partial class InMemoryWorkflowStore
{
	/// <summary>Tells whether the hub takes its steps in weighted order.</summary>
	private static bool IsWeighted(InMemoryHub hub) => hub.FairnessSettings?.Enabled == true;

	/// <summary>Gets the weight of a fairness key.</summary>
	private static int WeightOf(InMemoryHub hub, string fairnessKey)
		=> hub.FairnessKeys.GetValueOrDefault(fairnessKey)?.Weight
			?? hub.FairnessSettings?.DefaultWeight
			?? WorkflowLimitConstants.MIN_WEIGHT;

	/// <summary>Tells whether a step is among the tagged ones a claim can take now.</summary>
	private static bool IsInReadySet(InMemoryStepMessage step, DateTime now) => step.IsFairReady && step.VisibleAt <= now;

	/// <summary>
	/// Tags every step that has none, in the order they were scheduled, and first takes away the tags that a changed weight
	/// made wrong on steps nobody holds. The caller holds the lock of the database.
	/// </summary>
	/// <remarks>
	/// A queue is a level with either the steps without a limit or those of one limit and key. A tag is the clock of the
	/// queue, or the largest tag of the key in it when that is later, plus the share of the key. The clock is the smallest
	/// tag that waits in the queue. Steps without a limit look at the ready steps of their level first and, when nothing
	/// waits at all, at the largest tag of the level.
	/// </remarks>
	private static void TagSteps(InMemoryHub hub, DateTime now)
	{
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => step.LockToken is null && step.FairTag is not null))
		{
			if (step.FairWeight != WeightOf(hub, step.FairnessKey))
			{
				step.FairTag = null;
				step.IsFairReady = false;
			}
		}

		InMemoryStepMessage[] untagged = [.. hub.StepMessages.Values.Where(step => step.FairTag is null).OrderBy(step => step.Sequence)];
		if (untagged.Length == 0)
		{
			return;
		}

		Dictionary<WorkflowStepPriority, long> readyClocks = [];
		Dictionary<WorkflowStepPriority, long> levelLargest = [];
		Dictionary<(WorkflowStepPriority, string?, string?), long> waitingClocks = [];
		Dictionary<(WorkflowStepPriority, string?, string?, string), long> keyLargest = [];
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => step.FairTag is not null))
		{
			Note(step);
		}

		foreach (InMemoryStepMessage step in untagged)
		{
			bool isUnlimited = step.LimitName is null;
			long clock = isUnlimited && readyClocks.TryGetValue(step.Priority, out long ready) ? ready
				: waitingClocks.TryGetValue((step.Priority, step.LimitName, step.LimitKey), out long waiting) ? waiting
				: isUnlimited ? levelLargest.GetValueOrDefault(step.Priority)
				: 0;
			step.FairWeight = WeightOf(hub, step.FairnessKey);
			long chained = keyLargest.GetValueOrDefault((step.Priority, step.LimitName, step.LimitKey, step.FairnessKey));
			step.FairTag = Math.Max(clock, chained) + (WorkflowLimitConstants.TAG_SCALE / step.FairWeight);
			Note(step);
		}

		void Note(InMemoryStepMessage step)
		{
			long tag = step.FairTag!.Value;
			if (IsInReadySet(step, now))
			{
				KeepSmallest(readyClocks, step.Priority, tag);
			}
			else if (step.IsWaiting)
			{
				KeepSmallest(waitingClocks, (step.Priority, step.LimitName, step.LimitKey), tag);
			}

			KeepLargest(levelLargest, step.Priority, tag);
			KeepLargest(keyLargest, (step.Priority, step.LimitName, step.LimitKey, step.FairnessKey), tag);
		}
	}

	/// <summary>
	/// Moves the steps that can be claimed now into the ready set. One that was waiting, delayed or leased takes at least
	/// the clock of the set, so that the time it was away saved it no credit. The caller holds the lock of the database.
	/// </summary>
	/// <remarks>
	/// The clock of the set is its smallest tag, or else the largest tag of a leased step of the level. It is read before
	/// any step enters, so that steps entering together keep the order between them.
	/// </remarks>
	private static void EnterReadySet(InMemoryHub hub, DateTime now)
	{
		Dictionary<WorkflowStepPriority, long> readyClocks = [];
		Dictionary<WorkflowStepPriority, long> leasedLargest = [];
		List<InMemoryStepMessage> entering = [];
		foreach (InMemoryStepMessage step in hub.StepMessages.Values)
		{
			if (step.FairTag is not long tag || step.VisibleAt > now)
			{
				step.IsFairReady = false;
				if (step.LockToken is not null && step.FairTag is long leased)
				{
					KeepLargest(leasedLargest, step.Priority, leased);
				}
			}
			else if (step.IsFairReady)
			{
				KeepSmallest(readyClocks, step.Priority, tag);
			}
			else
			{
				entering.Add(step);
			}
		}

		foreach (InMemoryStepMessage step in entering)
		{
			long clock = readyClocks.TryGetValue(step.Priority, out long ready) ? ready : leasedLargest.GetValueOrDefault(step.Priority);
			step.FairTag = Math.Max(step.FairTag!.Value, clock);
			step.IsFairReady = true;
		}
	}

	private static void KeepSmallest<TKey>(Dictionary<TKey, long> values, TKey key, long value)
		where TKey : notnull
		=> values[key] = values.TryGetValue(key, out long held) ? Math.Min(held, value) : value;

	private static void KeepLargest<TKey>(Dictionary<TKey, long> values, TKey key, long value)
		where TKey : notnull
		=> values[key] = values.TryGetValue(key, out long held) ? Math.Max(held, value) : value;
}
