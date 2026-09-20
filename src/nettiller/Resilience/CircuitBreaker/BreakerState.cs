// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// The state of the circuit of one device, as <see cref="CircuitBreakerGuard"/> keeps it.
/// </summary>
/// <remarks>
/// <para>
/// The state is internal and is never a tag of a metric or a span: it says something about one device, and a device is not a bounded value.
/// </para>
/// </remarks>
internal enum BreakerState
{
	/// <summary>Connects are allowed; the circuit counts the transient connect failures in a row.</summary>
	Closed = 0,

	/// <summary>Connects are refused until the cooldown has passed.</summary>
	Open = 1,

	/// <summary>The cooldown has passed and one attempt, the probe, has been let through; every other attempt is refused until the probe has ended. The circuit stays half-open when the probe was given back, until another attempt becomes the probe.</summary>
	HalfOpen = 2,
}
