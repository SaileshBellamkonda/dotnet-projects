// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the circuit of an attempt is kept by the experimental protocol it names

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.CircuitBreaker;

/// <summary>
/// The connection guard that stops attempts to connect to a device that has failed to connect several times in a row, and lets one attempt through after a cooldown to find out whether the device is back.
/// </summary>
/// <remarks>
/// <para>
/// <b>The three states.</b> Every device has a circuit. It is <see cref="BreakerState.Closed"/> while connects are allowed: it counts the transient connect failures in a row. After <see cref="CircuitBreakerOptions.FailureThreshold"/> failures in a row it is
/// <see cref="BreakerState.Open"/>: every attempt is refused (<see cref="ConnectionRefusal.Busy"/>, reason code <c>circuit-breaker.open</c>), so no transport is created and the device is not contacted. When <see cref="CircuitBreakerOptions.Cooldown"/> has passed,
/// the next attempt is let through as the probe and the circuit is <see cref="BreakerState.HalfOpen"/>: exactly one probe is in flight at a time, and every other attempt is refused with the same code until it has ended. A probe that shows the device is up closes the
/// circuit (see below), a probe that fails to connect opens it again for another cooldown, and a probe that ended without saying anything about the device gives the probe back, so the next attempt becomes the probe.
/// </para>
/// <para>
/// <b>What counts.</b> Only a transient connect failure: an attempt that failed with <see cref="NetTillerFailureKind.ConnectFailed"/> or <see cref="NetTillerFailureKind.ConnectTimeout"/>. The outcome of an attempt carries the failure kind and not whether the
/// failure is retriable, so a connect failure that a classifier of the container marks as not retriable still counts. With the connect retry every attempt is a connect for the guard, so a call that makes three attempts and fails puts three failures on the circuit.
/// The count does not age: failures that come hours apart still add up, until the device shows it is up.
/// </para>
/// <para>
/// <b>What clears.</b> A connection that is made clears the count and closes a half-open circuit. So does a failure that shows the device answered. The rule: clear (close the half-open circuit, reset the closed count) when the outcome is a failure and (its kind is
/// <see cref="NetTillerFailureKind.AuthenticationFailed"/> with <see cref="ConnectionAttemptOutcome.IsDeviceRefusal"/> true, or its kind is <see cref="NetTillerFailureKind.HostKeyRejected"/>). A device that refused a login or whose host key was rejected is up, so wrong
/// credentials are not the business of the breaker (a lockout guard counts the refusals of the credentials), and a circuit that stayed open or half-open for a device that answers would refuse callers for a device that is reachable. A login that failed for a local
/// reason (a missing or undecodable credential: the kind is an authentication failure and <see cref="ConnectionAttemptOutcome.IsDeviceRefusal"/> is false) never reached the device, so it proves nothing about reachability and is neutral. Every other outcome says nothing about
/// the device and neither counts nor clears: a failure after the connect that is not one of these (a prompt that was not found, a read that timed out, a rejected configuration), a busy device, a refusal by another guard, a cancellation, an attempt that was never made and a
/// failure that is not classified. For a probe such an outcome gives the probe back, so the circuit stays half-open and the next attempt becomes the probe at once.
/// </para>
/// <para>
/// <b>Keys and state.</b> The state of a command-line attempt is kept for each device, by the identity of the device that the client computes (the device key of the target when it has one, otherwise host and port), compared without regard to the case of the letters, as the session pool does. The
/// identity is not canonical: a device that is reached under a name and under an address has two circuits. The credential domain is not part of the key: a device that cannot be reached cannot be reached with any credentials, and the guard is shared by every domain. An
/// attempt over an endpoint protocol (<see cref="ConnectionAttempt.Protocol"/>) is kept by the device and the protocol: a management service that is switched off refuses every connect and must not open the circuit of the command line, which is the way to switch it on again. The
/// guard is a singleton shared by every caller, and every state change happens under one lock that is held for a few instructions and never across a call.
/// </para>
/// <para>
/// <b>The table is bounded.</b> A device has an entry only while it has failed to connect and has not shown it is up since, so a device that never failed, or that connects, takes no place; the table holds at most <see cref="CircuitBreakerOptions.MaxTrackedDevices"/>
/// entries. When it is full, a device that fails for the first time may take the place of an entry that is not active (not an open circuit whose cooldown is running, not a half-open circuit with a probe in flight) and that has not changed for at least one cooldown, the
/// one that changed longest ago; counts do not decide. When there is none, that device is not tracked and is allowed, so the circuits that exist go on working and the devices beyond the bound fail open. A device that is tried less often than once per cooldown gains
/// little from the breaker, so its entry may be replaced. The search for the entry to replace visits the whole table under the lock, and runs only when a new device meets a full table: about 30 microseconds at 4096 entries and 120 at 16384.
/// </para>
/// <para>
/// <b>Limits.</b> The state is in memory and belongs to one process: another process, or another container in the same process, has a breaker of its own, and a restart forgets every circuit. The breaker looks at connect failures only, so it does not protect a device that
/// accepts a connection and then answers slowly or not at all, and a failure of something shared by many devices (a jump host, a proxy) opens the circuit of every device behind it. A session that the pool hands out again is not a connect: no attempt is made, the guard is
/// not asked, and a device with an open circuit can still be reached through a session that was already open. The probe has no lease and no watchdog: it is released by the outcome that the client reports for the attempt, which it reports once for every attempt that a guard
/// allowed, and the guard identifies the probe by the instance of the attempt it was asked about. A probe that is never observed leaves the circuit half-open for ever, and every other attempt is refused; that can happen only to a connect that neither ends nor honors its
/// cancellation, to a decorator that shows the guard another instance of the same attempt, or when the process runs out of memory in the middle of a decision. (A lease shorter than the connect timeout would let a second probe through next to a slow one.) The guard reads time
/// only from the <see cref="TimeProvider"/> it is given, so a test advances it without waiting.
/// </para>
/// <para>
/// A refusal tells the caller the reason code and nothing else (the fixed text of the client names neither the device nor a credential). What the guard records (see <see cref="CircuitBreakerTelemetry"/>) is bounded: the transitions of its circuits and the devices that met a full table, counted with the outcome as the only tag, and a message for an opened circuit, a closed circuit
/// and the first device that cannot be tracked. The state of a device is never a tag, and neither is the device, because a device is not a bounded value. It is recorded after the lock is released, by code that swallows the faults of a listener and of a logger: a fault that reached the guard after it had reserved the probe would leave the circuit half open for good.
/// </para>
/// </remarks>
internal sealed class CircuitBreakerGuard : IConnectionGuard
{
	/// <summary>The reason code of a refusal: <c>circuit-breaker.open</c>. It is all that a refusal tells the caller.</summary>
	internal const string OPEN_CODE = "circuit-breaker.open";

	private static readonly ConnectionGuardDecision _allowed = ConnectionGuardDecision.Allow();

	private static readonly ConnectionGuardDecision _refused = ConnectionGuardDecision.Deny(OPEN_CODE, ConnectionRefusal.Busy);

	private readonly Lock _gate = new();

	private readonly Dictionary<CircuitKey, Circuit> _circuits = [];

	private readonly TimeProvider _time;

	private readonly int _threshold;

	private readonly TimeSpan _cooldown;

	private readonly int _capacity;

	private readonly CircuitBreakerTelemetry _telemetry;

	// Whether the last device that failed for the first time and met a full table was not tracked: the message of a full table is written when this turns from false to true, once for each episode. It turns false again when a device is tracked. Read and written under the lock.
	private bool _overflowing;

	/// <summary>Initializes a new instance of the <see cref="CircuitBreakerGuard"/> class.</summary>
	/// <param name="options">The options; they are copied, so a later change to them is not seen.</param>
	/// <param name="timeProvider">The clock the cooldown is measured on, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <param name="meter">The meter the counters are created on, or <see langword="null"/> for a guard that counts nothing.</param>
	/// <param name="logger">The logger of the messages, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="options"/> does not validate; the message is fixed text and does not repeat a value.</exception>
	internal CircuitBreakerGuard(CircuitBreakerOptions options, TimeProvider? timeProvider = null, Meter? meter = null, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		if (new CircuitBreakerOptionsValidator().Validate(Options.DefaultName, options).Failed)
		{
			throw new ArgumentException("The options of the circuit breaker are not valid.", nameof(options));
		}

		_threshold = options.FailureThreshold;
		_cooldown = options.Cooldown;
		_capacity = options.MaxTrackedDevices;
		_time = timeProvider ?? TimeProvider.System;
		_telemetry = new CircuitBreakerTelemetry(meter, logger, _threshold, _cooldown, _capacity);
	}

	/// <summary>Gets how many devices the guard holds state for.</summary>
	/// <value>The number of devices that have failed to connect and have not connected since, at most <see cref="CircuitBreakerOptions.MaxTrackedDevices"/>.</value>
	internal int TrackedDevices
	{
		get
		{
			lock (_gate)
			{
				return _circuits.Count;
			}
		}
	}

	/// <summary>Gets the state of the circuit of a device.</summary>
	/// <param name="identity">The identity of the device, as <see cref="PolicyContext.Identity"/> gives it.</param>
	/// <param name="protocol">The endpoint protocol, or <see langword="null"/> for the circuit of the command line.</param>
	/// <returns>The state the circuit was left in by the last decision or outcome; <see cref="BreakerState.Closed"/> for a device that has no entry. An open circuit stays <see cref="BreakerState.Open"/> after its cooldown has passed, until an attempt is asked about.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="identity"/> is <see langword="null"/>.</exception>
	internal BreakerState StateOf(string identity, string? protocol = null)
	{
		ArgumentNullException.ThrowIfNull(identity);

		lock (_gate)
		{
			return _circuits.TryGetValue(new CircuitKey(identity, protocol), out Circuit? circuit) ? circuit.State : BreakerState.Closed;
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// A cancelled <paramref name="cancellationToken"/> is observed before anything is reserved, never after: an attempt that the guard allowed is told how it ended, and one that it never answered is not, so a probe taken for an
	/// answer that was thrown away would never be given back. The decision itself takes no time and never waits.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		cancellationToken.ThrowIfCancellationRequested();

		ConnectionGuardDecision decision;
		BreakerEvents events = BreakerEvents.None;
		lock (_gate)
		{
			if (!_circuits.TryGetValue(KeyOf(attempt), out Circuit? circuit))
			{
				return ValueTask.FromResult(_allowed);
			}

			long now = _time.GetTimestamp();
			switch (circuit.State)
			{
				case BreakerState.Open when _time.GetElapsedTime(circuit.Changed, now) >= _cooldown:
					circuit.State = BreakerState.HalfOpen;
					circuit.Probe = attempt;
					circuit.Changed = now;
					events = BreakerEvents.HalfOpened;
					decision = _allowed;
					break;
				case BreakerState.HalfOpen when circuit.Probe is null:
					// A probe that was given back is replaced by another one: the state does not change, so this is no transition.
					circuit.Probe = attempt;
					circuit.Changed = now;
					decision = _allowed;
					break;
				case BreakerState.Closed:
					decision = _allowed;
					break;
				default:
					decision = _refused;
					break;
			}
		}

		// After the lock, and never throwing: a probe that was reserved above and then not answered would never be observed.
		_telemetry.Record(events);
		return ValueTask.FromResult(decision);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> or <paramref name="outcome"/> is <see langword="null"/>.</exception>
	public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentNullException.ThrowIfNull(outcome);

		bool connected = outcome.Result is ConnectionAttemptResult.Connected;
		bool answered = outcome is { Result: ConnectionAttemptResult.Failed, FailureKind: NetTillerFailureKind.HostKeyRejected } or { Result: ConnectionAttemptResult.Failed, FailureKind: NetTillerFailureKind.AuthenticationFailed, IsDeviceRefusal: true } or { Result: ConnectionAttemptResult.Failed, FailureKind: NetTillerFailureKind.AuthorizationDenied };
		bool transient = outcome is { Result: ConnectionAttemptResult.Failed, FailureKind: NetTillerFailureKind.ConnectFailed or NetTillerFailureKind.ConnectTimeout };
		CircuitKey device = KeyOf(attempt);
		BreakerEvents events = BreakerEvents.None;

		lock (_gate)
		{
			long now = _time.GetTimestamp();
			if (!_circuits.TryGetValue(device, out Circuit? circuit))
			{
				if (transient)
				{
					events = Track(device, now);
				}
			}
			else
			{
				switch (circuit.State)
				{
					case BreakerState.Closed:
						if (connected || answered)
						{
							// A closed circuit that is cleared is the end of an entry, not a transition.
							_ = _circuits.Remove(device);
						}
						else if (transient)
						{
							circuit.Failures++;
							circuit.Changed = now;
							if (circuit.Failures >= _threshold)
							{
								circuit.State = BreakerState.Open;
								events = BreakerEvents.Opened;
							}
						}

						break;
					case BreakerState.HalfOpen when ReferenceEquals(circuit.Probe, attempt):
						if (connected || answered)
						{
							_ = _circuits.Remove(device);
							events = BreakerEvents.Closed;
						}
						else if (transient)
						{
							circuit.State = BreakerState.Open;
							circuit.Probe = null;
							circuit.Changed = now;
							events = BreakerEvents.Reopened;
						}
						else
						{
							circuit.Probe = null;
						}

						break;
					default:
						// An open circuit learns nothing from an attempt that was allowed before it opened, and a half-open one learns only from its probe: another outcome must not close it or give the probe back.
						break;
				}
			}
		}

		// After the lock, and never throwing: the state above is already changed, and a fault of a listener or a logger must not lose the outcome of the probe it follows.
		_telemetry.Record(events);
		return ValueTask.CompletedTask;
	}

	// Gives a device its first failure. A full table makes room only by replacing an entry that may be replaced; when there is none the device is not tracked (it fails open). A threshold of one opens the circuit at once. Answers what to record: the replaced circuit,
	// the device that was not tracked (and whether that begins an episode of a full table), the circuit that was opened at once. Called with the lock held.
	private BreakerEvents Track(CircuitKey device, long now)
	{
		BreakerEvents events = BreakerEvents.None;
		if (_circuits.Count >= _capacity)
		{
			if (!MakeRoom(now))
			{
				events = BreakerEvents.Untracked;
				if (!_overflowing)
				{
					events |= BreakerEvents.UntrackedBegan;
					_overflowing = true;
				}

				return events;
			}

			events = BreakerEvents.Replaced;
		}

		_overflowing = false;
		bool open = _threshold <= 1;
		_circuits[device] = new Circuit { State = open ? BreakerState.Open : BreakerState.Closed, Failures = 1, Changed = now };
		return open ? events | BreakerEvents.Opened : events;
	}

	// Removes the entry that may be replaced and has changed longest ago. An entry may be replaced when it is not active (not a half-open circuit with a probe in flight) and has not changed for at least one cooldown, which also means that an open circuit
	// is not replaced while its cooldown is running. Returns false when no entry may be replaced.
	private bool MakeRoom(long now)
	{
		CircuitKey? victim = null;
		long victimChanged = 0;
		foreach (KeyValuePair<CircuitKey, Circuit> entry in _circuits)
		{
			Circuit circuit = entry.Value;
			if (circuit.Probe is not null || _time.GetElapsedTime(circuit.Changed, now) < _cooldown)
			{
				continue;
			}

			if (victim is null || circuit.Changed < victimChanged)
			{
				victim = entry.Key;
				victimChanged = circuit.Changed;
			}
		}

		return victim is { } key && _circuits.Remove(key);
	}

	/// <summary>What the guard knows about one device: the state, the failures in a row, when it last changed, and the attempt that is the probe while it is half-open. Every member is read and written under the lock of the guard.</summary>
	private static CircuitKey KeyOf(ConnectionAttempt attempt) => new(attempt.Operation.Identity, attempt.Protocol);

	/// <summary>The key of a circuit: the device, and the endpoint protocol.</summary>
	/// <param name="Identity">The identity of the device, compared without regard to case.</param>
	/// <param name="Protocol">The endpoint protocol, or <see langword="null"/> for the command line.</param>
	internal readonly record struct CircuitKey(string Identity, string? Protocol)
	{
		/// <summary>Tells whether another key names the same device (without regard to case) and protocol (exactly).</summary>
		/// <param name="other">The other key.</param>
		/// <returns><see langword="true"/> when the keys name the same circuit.</returns>
		public bool Equals(CircuitKey other) => string.Equals(Identity, other.Identity, StringComparison.OrdinalIgnoreCase) && string.Equals(Protocol, other.Protocol, StringComparison.Ordinal);

		/// <summary>Gets a hash code that agrees with <see cref="Equals(CircuitKey)"/>.</summary>
		/// <returns>The hash code.</returns>
		public override int GetHashCode() => HashCode.Combine(Identity.GetHashCode(StringComparison.OrdinalIgnoreCase), Protocol?.GetHashCode(StringComparison.Ordinal) ?? 0);
	}

	private sealed class Circuit
	{
		/// <summary>Gets or sets the state.</summary>
		internal BreakerState State { get; set; }

		/// <summary>Gets or sets the transient connect failures in a row.</summary>
		internal int Failures { get; set; }

		/// <summary>Gets or sets the time of the last change on the clock of the guard: when the circuit opened, when its probe was let through, or when it last counted a failure.</summary>
		internal long Changed { get; set; }

		/// <summary>Gets or sets the attempt that is the probe, or <see langword="null"/> when none is in flight.</summary>
		internal ConnectionAttempt? Probe { get; set; }
	}
}
