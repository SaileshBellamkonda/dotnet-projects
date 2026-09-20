// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// What happened in one decision or one outcome of the circuit breaker, as the guard tells <see cref="CircuitBreakerTelemetry"/> after it has left its lock. One call can carry several flags (a first failure that replaces an idle circuit and opens its own at once).
/// </summary>
[Flags]
internal enum BreakerEvents
{
	/// <summary>Nothing worth recording happened.</summary>
	None = 0,

	/// <summary>A closed circuit reached the failure threshold and opened, or a device whose first failure met the threshold got an open circuit at once.</summary>
	Opened = 1,

	/// <summary>A half-open circuit whose probe failed to connect opened again.</summary>
	Reopened = 2,

	/// <summary>An open circuit whose cooldown had passed let one attempt through as the probe and is half open. A probe that was given back and is replaced by another one is not a change of state and is not this.</summary>
	HalfOpened = 4,

	/// <summary>A half-open circuit closed because its probe showed that the device is up. A closed circuit that is cleared by a connection is not a transition and is not this.</summary>
	Closed = 8,

	/// <summary>A first failure met a full table and took the place of an idle circuit.</summary>
	Replaced = 16,

	/// <summary>A first failure met a full table in which no circuit could be replaced, so the device is not tracked.</summary>
	Untracked = 32,

	/// <summary>The untracked device above is the first of an episode: the table had room (or a circuit was replaced) since the last one. Only this flag writes the message of a full table.</summary>
	UntrackedBegan = 64,
}
