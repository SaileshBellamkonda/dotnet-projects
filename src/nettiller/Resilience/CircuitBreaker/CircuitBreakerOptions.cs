// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// The settings of the circuit breaker: how many transient connect failures in a row open the circuit of a device, how long it stays open, and how many devices the breaker keeps state for.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to the whole container, not to a credential domain, because the connection guards of the governance seam are shared by every domain: they are the options without a name. The package binds no section of the configuration and needs no
/// <c>IConfiguration</c>: a host changes the options with <see cref="CircuitBreakerBuilderExtensions.UpdateCircuitBreaker"/>, or with the options pattern as it does any others (<c>services.Configure&lt;CircuitBreakerOptions&gt;(...)</c>, which can bind a section the host
/// chooses). They are validated when the host starts, so an invalid value fails the start of the application with a message that names the option and its limits and never the value. The options are read once, when the breaker is first created, which is when the client is
/// first resolved; a change after that is not seen.
/// </para>
/// <para>
/// <b>Defaults.</b> The defaults are the values the breaker has when nothing sets them: five failures in a row open a circuit (<see cref="FailureThreshold"/>), an open circuit lets a probe through after thirty seconds (<see cref="Cooldown"/>), and the breaker keeps state
/// for at most 16384 devices at once (<see cref="MaxTrackedDevices"/>). They are meant to protect a device that is down from a crowd of callers that each wait for a connect timeout, without refusing a device that has dropped a single connection; a host that connects over
/// a slow link, or that repeats a connect (the connect retry makes every attempt count, so with three attempts a single call that fails puts three failures on the circuit), sets its own.
/// </para>
/// </remarks>
public sealed class CircuitBreakerOptions
{
	/// <summary>The most <see cref="FailureThreshold"/> can be.</summary>
	internal const int MAX_FAILURE_THRESHOLD_LIMIT = 100;

	/// <summary>The most <see cref="MaxTrackedDevices"/> can be.</summary>
	internal const int MAX_TRACKED_DEVICES_LIMIT = 100_000;

	/// <summary>Gets or sets how many transient connect failures in a row open the circuit of a device.</summary>
	/// <value>From 1 to 100. The default is 5. A connection that is made clears the count of its device, and so does a failure that shows the device answered (a login that the device refused, or a rejected host key); any other failure that is not a connect failure neither counts nor clears it, and the count does not age.</value>
	public int FailureThreshold { get; set; } = 5;

	/// <summary>Gets or sets how long the circuit of a device stays open before one attempt, the probe, is let through.</summary>
	/// <value>A time greater than zero and at most one hour. The default is 30 seconds. The time is measured on the <see cref="TimeProvider"/> of the container, from the failure that opened the circuit, or from the failure of a probe that reopened it.</value>
	public TimeSpan Cooldown { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the most devices the breaker keeps state for at once.</summary>
	/// <value>From 1 to 100000. The default is 16384.</value>
	/// <remarks>
	/// <para>
	/// A device has state only while it has failed to connect and has not shown it is up since: a device that connects, or that never failed, takes no place. When a device fails for the first time and the table is full, it may take the place of an entry that is not active
	/// (not an open circuit whose cooldown is running, not a half-open circuit with a probe in flight) and that has not changed for at least one cooldown, the one that changed longest ago; counts do not decide. When there is none, that device is not tracked and is allowed:
	/// it fails open, and the circuits that exist go on working. A device that is tried less often than once per cooldown gains little from the breaker, so its entry may be replaced.
	/// </para>
	/// <para>
	/// <b>Sizing.</b> An entry is a circuit: a device that is reached over endpoint protocols takes one for its command line and one for each protocol that fails. Set the limit to at least the number of devices that can be failing to connect at once, with room for the devices that fail now and then (an entry stays for a cooldown after its last failure): an outage that reaches more devices than the table holds
	/// leaves the devices beyond it unprotected until entries go idle. The search for an entry to replace visits the whole table under a lock and runs only when a new device meets a full table, so a larger table costs memory (a few dozen bytes for each tracked device)
	/// and a longer scan in that case, about 30 microseconds at 4096 entries and 120 at 16384. A table that is too small shows: every device that is replaced or not tracked is one measurement of <c>nettiller.circuit.overflows</c> (the outcome <c>replaced</c> or <c>untracked</c>), and the first device that is not tracked after the table had room writes one Warning message (event id 14004).
	/// </para>
	/// </remarks>
	public int MaxTrackedDevices { get; set; } = 16384;
}
