// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Workflow.Ui.Services;

/// <summary>A page of an instance on the trail of the user.</summary>
/// <param name="InstanceId">The id of the instance.</param>
/// <param name="Name">The name of the workflow, or <see langword="null"/> until the page has read it.</param>
/// <param name="ExecutionId">
/// The execution the address of the page named, or <see langword="null"/> when it named none, so that a way back leads where
/// the Back button of the browser would.
/// </param>
public sealed record TrailEntry(string InstanceId, string? Name, string? ExecutionId);

/// <summary>
/// The workflows the user walked through to the instance page they are on, held in memory for one tab.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is kept in the address, a cookie or the storage of the browser, so a shared link, a reload and a new tab show no
/// ancestors. The service is scoped: one for each circuit in the Server render mode, one for each application in
/// WebAssembly. In the Server mode the prerender runs in a scope of its own and the circuit in another, so a page that is
/// loaded directly arrives once in each and gives a trail of itself alone both times: the first paint and the interactive
/// page show the same.
/// </para>
/// <para>
/// A trail belongs to one task hub. The same instance id in another hub is another workflow, so arriving in another hub
/// starts anew.
/// </para>
/// <para>
/// The trail grows by the links to a child workflow only: the page the link is on calls <see cref="Opened"/>, and the page it
/// leads to calls <see cref="Arrived"/>. The framework dispatches a click and a navigation as two events and promises no order
/// between them, so either may come first and the trail is the same. A click seen first is held for the arrival of the page it
/// names. A click seen after that arrival repairs it: the trail as it was before the arrival is kept until the next one, and
/// the link is applied to it.
/// </para>
/// <para>
/// A trail never holds an instance twice, and holds at most <see cref="MAXIMUM_ENTRIES"/> pages. Ids are data for the
/// screen; they are not checked as addresses here, as the links are built from them elsewhere.
/// </para>
/// <para>
/// Not thread-safe: it is used from the synchronization context of the renderer only. It does no I/O and starts no timer.
/// </para>
/// </remarks>
internal sealed class WorkflowTrail
{
	/// <summary>The most pages a trail holds; over that the oldest after the first one are dropped.</summary>
	public const int MAXIMUM_ENTRIES = 32;

	private readonly List<TrailEntry> _entries = [];
	private string? _taskHub;

	// The page the user is on; -1 for an empty trail. Pages after it are those a Forward of the browser leads to.
	private int _current = -1;

	// Whether pages were dropped between the first one and the one after it.
	private bool _dropped;

	// Whether the page was left: the trail is then forgotten unless a link of it explains the next arrival.
	private bool _left;

	// A link that was clicked and whose arrival has not been told yet.
	private Link? _link;

	// The trail before the last arrival at another page, for a click that is seen after it.
	private State? _before;

	/// <summary>Raised when the trail changed.</summary>
	public event EventHandler? Changed;

	/// <summary>Gets the pages that lie before the one the user is on, the first of the walk first.</summary>
	/// <value>A copy, empty for a page that was not reached from another.</value>
	public IReadOnlyList<TrailEntry> Ancestors => !_left && _current > 0 ? _entries.GetRange(0, _current) : [];

	/// <summary>Gets whether pages are missing from <see cref="Ancestors"/>, after the first one.</summary>
	/// <value><see langword="true"/> when the walk was longer than the trail holds.</value>
	public bool Truncated => !_left && _dropped && _current > 0;

	/// <summary>Tells whether a click is the one that opens a link in the same tab.</summary>
	/// <param name="args">The click.</param>
	/// <returns>
	/// <see langword="true"/> for the main button with no modifier key; with another button or a modifier the browser opens the
	/// link elsewhere, or not at all, and the page stays.
	/// </returns>
	public static bool IsPlainLeftClick(MouseEventArgs args)
	{
		ArgumentNullException.ThrowIfNull(args);

		return args is { Button: 0, CtrlKey: false, MetaKey: false, ShiftKey: false, AltKey: false };
	}

	/// <summary>Tells the trail that a link to a child workflow was clicked.</summary>
	/// <param name="taskHub">The hub of the page the link is on.</param>
	/// <param name="fromInstanceId">The instance of the page the link is on.</param>
	/// <param name="between">The levels between that page and the child, the nearest to the page first; empty for a direct child.</param>
	/// <param name="child">The workflow the link leads to, with the name the link shows for it.</param>
	/// <remarks>
	/// <para>
	/// Only for a plain click (<see cref="IsPlainLeftClick"/>). A link of a page that is not the one shown is ignored, with one
	/// exception: the click is seen after the arrival it led to, so the child is shown already and the page before it was the
	/// one the link is on. The trail is then repaired. A link never leads from one hub into another.
	/// </para>
	/// </remarks>
	public void Opened(string taskHub, string fromInstanceId, IReadOnlyList<TrailEntry> between, TrailEntry child)
	{
		ArgumentException.ThrowIfNullOrEmpty(taskHub);
		ArgumentException.ThrowIfNullOrEmpty(fromInstanceId);
		ArgumentNullException.ThrowIfNull(between);
		ArgumentNullException.ThrowIfNull(child);

		Link link = new(taskHub, fromInstanceId, [.. between], child);

		// The arrival was told first: the child is shown already, and the page before it was the one the link is on.
		if (!_left && IsCurrent(taskHub, child.InstanceId) && _before is { } before && before.IsAt(taskHub, fromInstanceId))
		{
			State now = Capture();
			TrailEntry shown = _entries[_current];
			Restore(before);
			Follow(link, shown.ExecutionId, shown.Name);
			_before = null;
			_link = null;
			RaiseIfChanged(now);
		}
		else if (IsCurrent(taskHub, fromInstanceId))
		{
			_link = link;
		}
	}

	/// <summary>Tells the trail that an instance page is shown.</summary>
	/// <param name="taskHub">The hub of the page.</param>
	/// <param name="instanceId">The instance of the page.</param>
	/// <param name="executionId">The execution the address names, or <see langword="null"/>.</param>
	/// <remarks>
	/// <para>
	/// A page that a clicked link of the page before it leads to is added after that page, with the levels between, and what lay
	/// ahead of it is dropped. Otherwise a page that is already on the trail becomes the one the user is on, and the pages after
	/// it stay, so that Forward restores them. Any other page starts a new trail of itself alone. A click that was held for
	/// another page is forgotten, unless the page told here is the one shown already: nothing was navigated to then.
	/// </para>
	/// </remarks>
	public void Arrived(string taskHub, string instanceId, string? executionId)
	{
		ArgumentException.ThrowIfNullOrEmpty(taskHub);
		ArgumentException.ThrowIfNullOrEmpty(instanceId);

		State before = Capture();
		Link? link = _link;

		// A page that is told again, for another execution say, is not a navigation: the click on it still waits for its
		// arrival, and the trail it was reached by is not replaced.
		if (!before.IsAt(taskHub, instanceId) || _left)
		{
			_before = before;
			_link = null;
		}

		if (link is not null && string.Equals(link.Child.InstanceId, instanceId, StringComparison.Ordinal)
			&& string.Equals(link.TaskHub, taskHub, StringComparison.Ordinal) && IsCurrent(taskHub, link.From))
		{
			Follow(link, executionId, name: null);
		}
		else
		{
			Show(taskHub, instanceId, executionId);
		}

		RaiseIfChanged(before);
	}

	/// <summary>Gives a page on the trail the name that was read for it.</summary>
	/// <param name="taskHub">The hub of the page that read it.</param>
	/// <param name="instanceId">The instance.</param>
	/// <param name="name">The name of the workflow.</param>
	public void SetName(string taskHub, string instanceId, string? name)
	{
		ArgumentException.ThrowIfNullOrEmpty(taskHub);
		ArgumentException.ThrowIfNullOrEmpty(instanceId);

		int index = IndexOf(taskHub, instanceId);

		if (index < 0 || string.Equals(_entries[index].Name, name, StringComparison.Ordinal))
		{
			return;
		}

		_entries[index] = _entries[index] with { Name = name };
		OnChanged();
	}

	/// <summary>Forgets the trail, as an instance page does that is left for another screen.</summary>
	/// <param name="taskHub">The hub of the page that is left.</param>
	/// <param name="instanceId">The instance of the page that is left.</param>
	/// <remarks>
	/// <para>
	/// Only the page the user is on forgets the trail. A page that is replaced by another is disposed after that one has
	/// arrived, and must not take its trail with it. A link of the page that is followed still leads on: the click, and its
	/// disposal, may come before the arrival.
	/// </para>
	/// </remarks>
	public void Leave(string taskHub, string instanceId)
	{
		ArgumentException.ThrowIfNullOrEmpty(taskHub);
		ArgumentException.ThrowIfNullOrEmpty(instanceId);

		if (_left || !IsCurrent(taskHub, instanceId))
		{
			return;
		}

		_left = true;
		OnChanged();
	}

	// Makes a page the one the user is on, without a link that leads to it.
	private void Show(string taskHub, string instanceId, string? executionId)
	{
		int index = _left ? -1 : IndexOf(taskHub, instanceId);

		if (index < 0)
		{
			Clear(taskHub);
			_entries.Add(new TrailEntry(instanceId, Name: null, executionId));
			_current = 0;
		}
		else
		{
			_current = index;
			_entries[index] = _entries[index] with { ExecutionId = executionId };
		}
	}

	// Adds what a link leads through after the page the user is on. What lay ahead is dropped, and a workflow that is on the
	// trail already cuts it back to before that, so that none is on it twice.
	private void Follow(Link link, string? executionId, string? name)
	{
		Cut(_current + 1);

		foreach (TrailEntry entry in link.Between)
		{
			Add(link.TaskHub, entry with { ExecutionId = null });
		}

		Add(link.TaskHub, link.Child with { Name = name ?? link.Child.Name, ExecutionId = executionId });

		while (_entries.Count > MAXIMUM_ENTRIES)
		{
			_entries.RemoveAt(1);
			_dropped = true;
		}

		_current = _entries.Count - 1;
		_left = false;
	}

	private void Add(string taskHub, TrailEntry entry)
	{
		int index = IndexOf(taskHub, entry.InstanceId);

		if (index >= 0)
		{
			Cut(index);
		}

		_entries.Add(entry);
	}

	private bool IsCurrent(string taskHub, string instanceId) => _current >= 0 && IndexOf(taskHub, instanceId) == _current;

	private int IndexOf(string taskHub, string instanceId)
		=> string.Equals(_taskHub, taskHub, StringComparison.Ordinal)
			? _entries.FindIndex(entry => string.Equals(entry.InstanceId, instanceId, StringComparison.Ordinal))
			: -1;

	private void Clear(string? taskHub)
	{
		_entries.Clear();
		_taskHub = taskHub;
		_current = -1;
		_dropped = false;
		_left = false;
	}

	// Removes the pages from an index on. What was dropped stood before the second page, so it goes with that one.
	private void Cut(int from)
	{
		if (from < _entries.Count)
		{
			_entries.RemoveRange(from, _entries.Count - from);

			if (from <= 1)
			{
				_dropped = false;
			}
		}
	}

	private State Capture() => new(_taskHub, [.. _entries], _current, _dropped, _left);

	private void Restore(State state)
	{
		Clear(state.TaskHub);
		_entries.AddRange(state.Entries);
		_current = state.Current;
		_dropped = state.Dropped;
	}

	private void RaiseIfChanged(State before)
	{
		if (!string.Equals(before.TaskHub, _taskHub, StringComparison.Ordinal) || before.Current != _current || before.Dropped != _dropped
			|| before.Left != _left || !before.Entries.SequenceEqual(_entries))
		{
			OnChanged();
		}
	}

	private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

	private sealed record Link(string TaskHub, string From, IReadOnlyList<TrailEntry> Between, TrailEntry Child);

	private sealed record State(string? TaskHub, TrailEntry[] Entries, int Current, bool Dropped, bool Left)
	{
		public bool IsAt(string taskHub, string instanceId)
			=> Current >= 0 && string.Equals(TaskHub, taskHub, StringComparison.Ordinal)
				&& string.Equals(Entries[Current].InstanceId, instanceId, StringComparison.Ordinal);
	}
}
