// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// What happened in one decision or one outcome of the lockout guard, as the guard tells <see cref="LockoutTelemetry"/> after it has left its lock. One call can carry several flags (a first refusal that replaces an idle entry and locks its own pair at once).
/// </summary>
[Flags]
internal enum LockoutEvents
{
	/// <summary>Nothing worth recording happened.</summary>
	None = 0,

	/// <summary>A pair reached the refusal limit and its cooldown started; a pair that reaches the limit again after a cooldown is a new lock.</summary>
	Locked = 1,

	/// <summary>An attempt was refused because its pair is locked.</summary>
	Refused = 2,

	/// <summary>A pair that was refused by the device for the first time met a full table and took the place of an idle entry.</summary>
	Replaced = 4,

	/// <summary>A pair that was refused by the device for the first time met a full table in which no entry could be replaced, so the pair is not counted.</summary>
	Untracked = 8,

	/// <summary>The untracked pair above is the first of an episode: the table had room (or an entry was replaced) since the last one. Only this flag writes the message of a full table.</summary>
	UntrackedBegan = 16,
}
