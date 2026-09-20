// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The instruments that the connection guards of this package put on the meter of NetTiller, declared in one place: the name, the unit, the tag keys and the description of each, and the values of the one tag they use.
/// </summary>
/// <remarks>
/// <para>
/// <b>Declared here, created once.</b> NetTiller.Core keeps its own catalogue closed and grants this package nothing, so the package declares what it adds: the guards create their counters from these declarations (<see cref="InstrumentInfo.CreateCounter"/>) on the meter of
/// <see cref="NetTillerTelemetry"/>, and no guard names an instrument anywhere else. The tests of the package pin every field of every declaration, and scan the sources for a second place that creates a counter.
/// </para>
/// <para>
/// <b>Only the outcome is a tag.</b> The tag key of every instrument that has one is <see cref="NetTillerTelemetryNames.TAG_OUTCOME"/>, and its value is one of the constants below, a small closed set. A device, a host, a credential and the state of a circuit are never tags: a device is
/// not a bounded value, so it has no series of its own. The counters count what the guards do (a refusal, a transition, a table that was full); they cannot say which device it was, and the logs of the guards do not say either.
/// </para>
/// <para>
/// The connect retry of this package has no entry here: its counter is the one of the engine (<see cref="NetTillerTelemetry.ConnectRetried"/>).
/// </para>
/// </remarks>
internal static class ResilienceInstruments
{
	/// <summary>The outcome of a circuit that opened: it was closed and reached the failure limit, or it was half open and its probe failed to connect.</summary>
	internal const string OUTCOME_OPENED = "opened";

	/// <summary>The outcome of a circuit that was open, whose cooldown had passed, and that let one attempt through as the probe.</summary>
	internal const string OUTCOME_HALF_OPENED = "half_opened";

	/// <summary>The outcome of a half-open circuit whose probe showed that the device is up.</summary>
	internal const string OUTCOME_CLOSED = "closed";

	/// <summary>The outcome of a first failure that met a full table and took the place of an entry that had been idle for a cooldown.</summary>
	internal const string OUTCOME_REPLACED = "replaced";

	/// <summary>The outcome of a first failure that met a full table in which no entry could be replaced: it is not tracked, and its device is allowed.</summary>
	internal const string OUTCOME_UNTRACKED = "untracked";

	/// <summary>The counter of the attempts that the token bucket refused: all three reasons (the bucket of the device is empty, the table is full of buckets in use, the guard failed). It has no tag.</summary>
	internal static readonly InstrumentInfo RateLimitRejected = new("nettiller.ratelimit.rejected", "{attempt}", [], "The attempts to connect to a device that the token bucket refused.");

	/// <summary>The counter of the transitions of the circuits of the circuit breaker. Its one tag is the outcome: opened, half_opened or closed.</summary>
	internal static readonly InstrumentInfo CircuitTransitions = new("nettiller.circuit.transitions", "{transition}", [NetTillerTelemetryNames.TAG_OUTCOME], "The transitions of the circuits of the circuit breaker: opened, half opened or closed.");

	/// <summary>The counter of the first failures that met a full table of the circuit breaker. Its one tag is the outcome: replaced or untracked.</summary>
	internal static readonly InstrumentInfo CircuitOverflows = new("nettiller.circuit.overflows", "{device}", [NetTillerTelemetryNames.TAG_OUTCOME], "The devices that failed to connect and met a full table of the circuit breaker: an idle circuit was replaced, or the device was not tracked.");

	/// <summary>The counter of the locks of the lockout guard: a pair of a device and credentials reached the refusal limit and its cooldown started. It has no tag.</summary>
	internal static readonly InstrumentInfo LockoutLocks = new("nettiller.lockout.locks", "{lock}", [], "The times a pair of a device and credentials reached the refusal limit of the lockout guard and was locked for the cooldown.");

	/// <summary>The counter of the attempts that the lockout guard refused because the pair was locked. It has no tag.</summary>
	internal static readonly InstrumentInfo LockoutRefusals = new("nettiller.lockout.refusals", "{attempt}", [], "The attempts to connect to a device that the lockout guard refused because the pair of the device and its credentials was locked.");

	/// <summary>The counter of the refusals by a device that met a full table of the lockout guard. Its one tag is the outcome: replaced or untracked.</summary>
	internal static readonly InstrumentInfo LockoutOverflows = new("nettiller.lockout.overflows", "{pair}", [NetTillerTelemetryNames.TAG_OUTCOME], "The pairs of a device and credentials that were refused by the device and met a full table of the lockout guard: an idle entry was replaced, or the pair was not counted.");

	/// <summary>The tag of an opened circuit.</summary>
	internal static readonly KeyValuePair<string, object?> OpenedTag = new(NetTillerTelemetryNames.TAG_OUTCOME, OUTCOME_OPENED);

	/// <summary>The tag of a half-opened circuit.</summary>
	internal static readonly KeyValuePair<string, object?> HalfOpenedTag = new(NetTillerTelemetryNames.TAG_OUTCOME, OUTCOME_HALF_OPENED);

	/// <summary>The tag of a closed circuit.</summary>
	internal static readonly KeyValuePair<string, object?> ClosedTag = new(NetTillerTelemetryNames.TAG_OUTCOME, OUTCOME_CLOSED);

	/// <summary>The tag of a table entry that was replaced.</summary>
	internal static readonly KeyValuePair<string, object?> ReplacedTag = new(NetTillerTelemetryNames.TAG_OUTCOME, OUTCOME_REPLACED);

	/// <summary>The tag of a newcomer that could not be tracked.</summary>
	internal static readonly KeyValuePair<string, object?> UntrackedTag = new(NetTillerTelemetryNames.TAG_OUTCOME, OUTCOME_UNTRACKED);

	/// <summary>Every instrument that this package declares, in the order of the guards.</summary>
	internal static readonly IReadOnlyList<InstrumentInfo> All =
	[
		RateLimitRejected,
		CircuitTransitions,
		CircuitOverflows,
		LockoutLocks,
		LockoutRefusals,
		LockoutOverflows,
	];

	/// <summary>Counts one occurrence in a counter with an outcome, or does nothing when the guard has no counter (the container has no telemetry of NetTiller).</summary>
	/// <param name="counter">The counter, or <see langword="null"/> for a guard that counts nothing.</param>
	/// <param name="outcome">The tag of the outcome; one of the five tags of this class.</param>
	internal static void Count(Counter<long>? counter, KeyValuePair<string, object?> outcome) => counter?.Add(1, outcome);
}
