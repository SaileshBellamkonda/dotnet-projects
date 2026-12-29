// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The data of every task hub of the in-memory stores of one service provider, and the one lock that guards it.
/// </summary>
/// <remarks>
/// An operation holds <see cref="Gate"/> from its first read to its last write, which is what a transaction is to a
/// database store. Nothing of <see cref="InMemoryHub"/> may be read or written without it.
/// </remarks>
internal sealed class InMemoryWorkflowDatabase
{
	private readonly Dictionary<string, InMemoryHub> _hubs = new(StringComparer.Ordinal);
	private readonly Dictionary<string, InMemoryWorkSignal> _workSignals = new(StringComparer.Ordinal);
	private readonly Dictionary<string, List<InMemoryChangeSubscription>> _watches = new(StringComparer.Ordinal);
	private readonly Dictionary<string, long> _deletedScheduleRevisions = new(StringComparer.Ordinal);

	/// <summary>Gets the lock that guards every hub.</summary>
	internal Lock Gate { get; } = new();

	/// <summary>Gets the data of every hub. The caller holds <see cref="Gate"/> while it reads them.</summary>
	internal IEnumerable<InMemoryHub> Hubs => _hubs.Values;

	/// <summary>Gets the data of a hub, creating an empty one for a name that has none. The caller holds <see cref="Gate"/>.</summary>
	/// <param name="name">The name of the hub.</param>
	/// <returns>The data of the hub.</returns>
	internal InMemoryHub GetHub(string name)
	{
		if (!_hubs.TryGetValue(name, out InMemoryHub? hub))
		{
			hub = new InMemoryHub();
			_hubs.Add(name, hub);
		}

		return hub;
	}

	/// <summary>Gets the work signal of a hub. The caller holds <see cref="Gate"/>.</summary>
	/// <remarks>It outlives the data of the hub, so that who waits on a deleted hub is woken by the work of its successor.</remarks>
	/// <param name="name">The name of the hub.</param>
	/// <returns>The signal of the hub.</returns>
	internal InMemoryWorkSignal GetWorkSignal(string name)
	{
		if (!_workSignals.TryGetValue(name, out InMemoryWorkSignal? signal))
		{
			signal = new InMemoryWorkSignal();
			_workSignals.Add(name, signal);
		}

		return signal;
	}

	/// <summary>Gets the watches of the change feed of a hub, of every store on it. The caller holds <see cref="Gate"/>.</summary>
	/// <remarks>Like the signal, they outlive the data of the hub.</remarks>
	/// <param name="name">The name of the hub.</param>
	/// <returns>The watches, which the caller may add to and remove from.</returns>
	internal List<InMemoryChangeSubscription> GetWatches(string name)
	{
		if (!_watches.TryGetValue(name, out List<InMemoryChangeSubscription>? watches))
		{
			watches = [];
			_watches.Add(name, watches);
		}

		return watches;
	}

	/// <summary>Gets the highest revision that a deleted schedule of a hub had, or 0. The caller holds <see cref="Gate"/>.</summary>
	/// <remarks>Like the signal, it outlives the data of the hub, so that no revision is used twice for one schedule id.</remarks>
	/// <param name="name">The name of the hub.</param>
	/// <returns>The revision that a new schedule of the hub starts above.</returns>
	internal long GetDeletedScheduleRevision(string name) => _deletedScheduleRevisions.GetValueOrDefault(name);

	/// <summary>Notes the revision of a schedule that is deleted. The caller holds <see cref="Gate"/>.</summary>
	/// <param name="name">The name of the hub.</param>
	/// <param name="revision">The revision the schedule had.</param>
	internal void KeepDeletedScheduleRevision(string name, long revision)
		=> _deletedScheduleRevisions[name] = Math.Max(revision, GetDeletedScheduleRevision(name));

	/// <summary>Removes a hub and everything it holds. The caller holds <see cref="Gate"/>.</summary>
	/// <param name="name">The name of the hub.</param>
	internal void RemoveHub(string name)
	{
		if (_hubs.Remove(name, out InMemoryHub? hub))
		{
			foreach (InMemorySchedule schedule in hub.Schedules.Values)
			{
				KeepDeletedScheduleRevision(name, schedule.State.Revision);
			}
		}
	}
}
