// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An ordered, thread-safe list of the events that the doubles of one test report, so a test can assert the order in which the parts of a call ran.
/// </summary>
internal sealed class EventLog
{
	private readonly Lock _gate = new();

	private readonly List<string> _events = [];

	/// <summary>Gets a snapshot of the events, in order.</summary>
	public IReadOnlyList<string> Events
	{
		get
		{
			lock (_gate)
			{
				return [.. _events];
			}
		}
	}

	/// <summary>Appends an event.</summary>
	/// <param name="name">The event.</param>
	public void Add(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		lock (_gate)
		{
			_events.Add(name);
		}
	}
}
