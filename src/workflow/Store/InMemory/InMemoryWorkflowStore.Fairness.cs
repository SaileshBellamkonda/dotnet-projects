// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;
using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>
/// The tags of weighted order between fairness keys. A step takes the smallest tag of its level that is ready or admitted
/// next, and a step of a heavier key gets tags that lie closer together. Each queue stores the tag of its latest service,
/// its clock, which only a claim or an admission moves. A queue is the ready steps of a level, which also holds the steps
/// without a limit, or the steps of a level that wait for one limit and key. A step that is not due has no place until it
/// comes due, so that it holds back no later step of its key.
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

	/// <summary>Gets how far apart the tags of two steps of a fairness key lie.</summary>
	private static long StrideOf(InMemoryHub hub, string fairnessKey)
		=> WorkflowLimitConstants.TAG_SCALE / WeightOf(hub, fairnessKey);

	/// <summary>Gets the queue a step arrives in.</summary>
	private static (WorkflowStepPriority, string?, string?) QueueOf(InMemoryStepMessage step)
		=> (step.Priority, step.LimitName, step.LimitKey);

	/// <summary>Moves the clock of a queue to a tag that was served. A clock never goes back.</summary>
	private static void MoveClock(InMemoryHub hub, (WorkflowStepPriority, string?, string?) queue, long tag)
		=> hub.Clocks[queue] = Math.Max(hub.Clocks.GetValueOrDefault(queue), tag);

	/// <summary>
	/// Gets the tag a step competes with in a queue. One that fell behind the clock competes one stride after it, so that
	/// the time it was away or held back saved its key no credit.
	/// </summary>
	private static long CompetingTag(InMemoryHub hub, (WorkflowStepPriority, string?, string?) queue, InMemoryStepMessage step)
	{
		long clock = hub.Clocks.GetValueOrDefault(queue);
		// Not null: only tagged steps compete.
		return step.FairTag!.Value < clock ? clock + StrideOf(hub, step.FairnessKey) : step.FairTag.Value;
	}

	/// <summary>
	/// Tags every step that has none, and every waiting one that came due without a place, in the order they were
	/// scheduled: the clock of its queue, or the largest tag its key has queued there when that is later, plus the stride
	/// of the key. A step that is not due gets no place. The caller holds the lock of the database.
	/// </summary>
	/// <remarks>
	/// Running steps are queued no more. A step admitted under a limit has left the queue of the limit, and its tag may
	/// since have moved up to the clock of the ready steps, so only waiting steps count there.
	/// </remarks>
	private static void TagSteps(InMemoryHub hub, DateTime now)
	{
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => step.FairTag is null && step.AvailableAt > now))
		{
			step.FairTag = InMemoryStepMessage.UNPLACED;
		}

		// An admitted step takes its place as it enters the ready set.
		InMemoryStepMessage[] untagged = [.. hub.StepMessages.Values
			.Where(step => step.FairTag is null
				|| (step.FairTag == InMemoryStepMessage.UNPLACED && step.IsWaiting && step.AvailableAt <= now))
			.OrderBy(step => step.Sequence)];
		if (untagged.Length == 0)
		{
			return;
		}

		Dictionary<((WorkflowStepPriority, string?, string?) Queue, string FairnessKey), long> largest = [];
		foreach (InMemoryStepMessage step in hub.StepMessages.Values.Where(step => step.FairTag is < InMemoryStepMessage.UNPLACED))
		{
			Note(step);
		}

		foreach (InMemoryStepMessage step in untagged)
		{
			(WorkflowStepPriority, string?, string?) queue = QueueOf(step);
			long chained = largest.GetValueOrDefault((queue, step.FairnessKey));
			step.FairTag = Math.Max(hub.Clocks.GetValueOrDefault(queue), chained) + StrideOf(hub, step.FairnessKey);
			Note(step);
		}

		void Note(InMemoryStepMessage step)
		{
			if (step.LockToken is null && (step.LimitName is null || step.IsWaiting))
			{
				// Not null: only a step that has its tag is noted.
				KeepLargest(largest, (QueueOf(step), step.FairnessKey), step.FairTag!.Value);
			}
		}
	}

	/// <summary>
	/// Gets the tag a waiting step competes with for admission. One that fell behind the clock of its queue keeps the place
	/// it was last compared at, until the clock passes that too.
	/// </summary>
	private static long TagForAdmission(InMemoryHub hub, InMemoryStepMessage step)
	{
		(WorkflowStepPriority, string?, string?) queue = QueueOf(step);
		long clock = hub.Clocks.GetValueOrDefault(queue);
		return step.FairTag < clock && step.AdmissionTag >= clock ? step.AdmissionTag.Value : CompetingTag(hub, queue, step);
	}

	/// <summary>
	/// Gives the waiting steps in weighted order: the higher level first, then, among the first steps of each key in each
	/// queue, the one whose competing tag lies least far from the clock its queue had when the call began, as the clocks of
	/// queues are not comparable. The clock of a limit moves to the tag of each step the caller admits from it. The first
	/// step of a key that fell behind and is left waiting for a limit stores the tag it competed with. The caller holds the
	/// lock of the database.
	/// </summary>
	/// <remarks>
	/// The caller admits a step, or leaves it waiting, before it takes the next one. A head keeps the tag it had when it
	/// joined the comparison, so that the admissions of other keys in the same call do not push it further back. Without the
	/// stored tag, every admission of a heavier key would move the clock and put a lighter one behind it again.
	/// </remarks>
	/// <param name="hub">The hub of the steps.</param>
	/// <param name="waiting">The waiting steps.</param>
	/// <param name="hasRoom">Tells whether the limit and the cap of a step have room as the call begins.</param>
	private static IEnumerable<InMemoryStepMessage> InWeightedOrder(
		InMemoryHub hub,
		IEnumerable<InMemoryStepMessage> waiting,
		Func<InMemoryStepMessage, bool> hasRoom)
	{
		Dictionary<(WorkflowStepPriority, string?, string?), long> clocks = new(hub.Clocks);
		PriorityQueue<(Queue<InMemoryStepMessage> Steps, bool Competes, long Tag), (WorkflowStepPriority Priority, long Distance, long Sequence)> lanes = new();
		foreach (IGrouping<((WorkflowStepPriority, string?, string?), string), InMemoryStepMessage> group
			in waiting.GroupBy(step => (QueueOf(step), step.FairnessKey)))
		{
			Queue<InMemoryStepMessage> steps = new(group.OrderBy(step => step.FairTag).ThenBy(step => step.Sequence));
			Add(steps, hasRoom(steps.Peek()));
		}

		// One stored tag for each limit and fairness key, on the highest level passed over.
		HashSet<(string?, string?, string)> stored = [];
		while (lanes.TryDequeue(out (Queue<InMemoryStepMessage> Steps, bool Competes, long Tag) lane, out _))
		{
			InMemoryStepMessage step = lane.Steps.Dequeue();
			yield return step;

			// Steps without a limit share the clock of the ready steps, which only a claim moves.
			if (step.LimitName is not null)
			{
				if (!step.IsWaiting)
				{
					if (lane.Tag != InMemoryStepMessage.UNPLACED)
					{
						MoveClock(hub, QueueOf(step), lane.Tag);
					}
				}
				else if (lane.Competes && lane.Tag > step.FairTag && stored.Add((step.LimitName, step.LimitKey, step.FairnessKey)))
				{
					step.AdmissionTag = lane.Tag;
				}
			}

			if (lane.Steps.Count > 0)
			{
				Add(lane.Steps, lane.Competes);
			}
		}

		void Add(Queue<InMemoryStepMessage> steps, bool competes)
		{
			InMemoryStepMessage head = steps.Peek();
			long tag = TagForAdmission(hub, head);
			lanes.Enqueue((steps, competes, tag), (head.Priority, tag - clocks.GetValueOrDefault(QueueOf(head)), head.Sequence));
		}
	}

	/// <summary>
	/// Moves the steps that can be claimed now into the ready set. One that was never claimed takes its competing tag
	/// there, and one without a place takes it one stride after the clock; both at least one stride after the other ready
	/// steps of their key. The caller holds the lock of the database.
	/// </summary>
	/// <remarks>
	/// Without the second rule all the steps of a key that fell behind would take the same tag when they enter together, as
	/// after a lifted cap, and start one after the other before any other key had its turn.
	/// </remarks>
	private static void EnterReadySet(InMemoryHub hub, DateTime now)
	{
		Dictionary<(WorkflowStepPriority, string), long> largest = [];
		List<InMemoryStepMessage> entering = [];
		foreach (InMemoryStepMessage step in hub.StepMessages.Values)
		{
			if (step.FairTag is not long tag || step.VisibleAt > now)
			{
				step.IsFairReady = false;
			}
			else if (step.IsFairReady)
			{
				KeepLargest(largest, (step.Priority, step.FairnessKey), tag);
			}
			else
			{
				entering.Add(step);
			}
		}

		foreach (InMemoryStepMessage step in entering.OrderBy(step => step.FairTag).ThenBy(step => step.Sequence))
		{
			(WorkflowStepPriority, string) key = (step.Priority, step.FairnessKey);
			bool isUnplaced = step.FairTag == InMemoryStepMessage.UNPLACED;
			if (isUnplaced || step.DequeueCount == 0)
			{
				long tag = isUnplaced
					? hub.Clocks.GetValueOrDefault((step.Priority, null, null)) + StrideOf(hub, step.FairnessKey)
					: CompetingTag(hub, (step.Priority, null, null), step);
				step.FairTag = largest.TryGetValue(key, out long ready) ? Math.Max(tag, ready + StrideOf(hub, step.FairnessKey)) : tag;
			}

			// Not null: an untagged step was left out above, and the others were given a tag.
			KeepLargest(largest, key, step.FairTag!.Value);
			step.IsFairReady = true;
		}
	}

	/// <summary>
	/// Drops the clocks of the limits and keys that hold no step, so that keys no longer used do not add up.
	/// </summary>
	private static void RemoveIdleClocks(InMemoryHub hub)
	{
		HashSet<(WorkflowStepPriority, string?, string?)> used = [.. hub.StepMessages.Values.Select(QueueOf)];
		foreach ((WorkflowStepPriority Priority, string? LimitName, string? LimitKey) queue in hub.Clocks.Keys)
		{
			if (queue.LimitName is not null && !used.Contains(queue))
			{
				hub.Clocks.Remove(queue);
			}
		}
	}

	private static void KeepLargest<TKey>(Dictionary<TKey, long> values, TKey key, long value)
		where TKey : notnull
		=> values[key] = values.TryGetValue(key, out long held) ? Math.Max(held, value) : value;
}
