// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// The connection guard that counts the refusals of the credentials by a device and refuses further attempts for a cooldown once the count reaches its limit.
/// </summary>
/// <remarks>
/// <para>
/// The state is a table with one entry for each pair of a device (<see cref="PolicyContext.Identity"/>, compared ignoring case) and a set of credentials (the fingerprint of the attempt, compared exactly), guarded by one lock: every operation on it
/// is a lookup or an update that takes constant time, except the search for the entry that makes room when the table is full, and a reset, which read the table once. Nothing waits while the lock is held, so the guard never blocks its caller and never
/// holds the slot of a device longer than it takes to read a table. The time is read from the <see cref="TimeProvider"/> the guard was given, by its monotonic timestamp.
/// </para>
/// <para>
/// An entry holds the number of consecutive refusals by the device, at most the limit; the moment the count reached the limit, which starts the cooldown; and the time and the order in which the entries were counted, which decide which entry may make room. A pair is
/// locked while its count is at the limit and the cooldown, measured from the moment the limit was reached, has not passed. When the cooldown has passed the entry stays with its count at the limit, so the next refusal by the device locks the pair again
/// at once; only a connection, a reset or the removal of the entry to make room clears it. A refusal that arrives while the pair is locked belongs to an attempt that was allowed before the limit was reached, and changes nothing. The key of an entry prints
/// neither the device nor the fingerprint.
/// </para>
/// <para>
/// <b>The table is bounded</b> (<see cref="LockoutGuardOptions.MaxTrackedEntries"/>), and a full table has two modes that the guard reports with counters and with a message (see <see cref="LockoutTelemetry"/>). When the table is full and a new pair arrives, the new pair may replace only an entry that is not in a
/// cooldown and has not been counted for at least one cooldown, the one that was counted longest ago; a pair that is tried less often than once per cooldown gains little from the guard, so it may be replaced. When there is no such entry, the new pair
/// is not counted (it fails open) and the entries keep their counts, so the first pairs of a fleet that is larger than the table still reach the limit. The remarks of <see cref="LockoutGuardOptions"/> say how to size the table.
/// </para>
/// <para>
/// The guard never throws for an attempt: the engine refuses an attempt for a guard that does, and a guard that protects an account must not turn a fault of its own into a refusal that looks like a lockout. A fault inside the observation of an
/// outcome is dropped by the engine, and the count of that attempt is lost. What the guard records (a lock, a refusal, a pair that met a full table) is written after the lock is released and by code that swallows the faults of a listener and of a logger, so telemetry can neither
/// stall the table nor turn an allowed attempt into a refusal nor lose a count.
/// </para>
/// </remarks>
internal sealed class DeviceLockoutGuard : IConnectionGuard, ILockoutGuard
{
	/// <summary>The reason code of a refusal: <c>lockout.active</c>. It is all that a refusal tells the caller.</summary>
	internal const string LOCKED_OUT_CODE = "lockout.active";

	private static readonly ConnectionGuardDecision _allowed = ConnectionGuardDecision.Allow();

	private static readonly ConnectionGuardDecision _lockedOut = ConnectionGuardDecision.Deny(LOCKED_OUT_CODE, ConnectionRefusal.LockedOut);

	private readonly Lock _gate = new();

	private readonly Dictionary<AttemptKey, Entry> _entries = [];

	private readonly TimeProvider _time;

	private readonly int _maxRefusals;

	private readonly TimeSpan _cooldown;

	private readonly int _capacity;

	private readonly LockoutTelemetry _telemetry;

	private long _sequence;

	// Whether the last pair that was refused by the device for the first time and met a full table was not counted: the message of a full table is written when this turns from false to true, once for each episode. It turns false again when a pair is counted. Read and written under the lock.
	private bool _overflowing;

	/// <summary>Creates the guard.</summary>
	/// <param name="options">The options, which the caller has validated; their values are read once.</param>
	/// <param name="time">The clock of the cooldown.</param>
	/// <param name="meter">The meter the counters are created on, or <see langword="null"/> for a guard that counts nothing.</param>
	/// <param name="logger">The logger of the messages, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
	internal DeviceLockoutGuard(LockoutGuardOptions options, TimeProvider time, Meter? meter = null, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(time);

		_time = time;
		_maxRefusals = options.MaxRefusals;
		_cooldown = options.Cooldown;
		_capacity = options.MaxTrackedEntries;
		_telemetry = new LockoutTelemetry(meter, logger, _maxRefusals, _cooldown, _capacity);
	}

	/// <summary>Gets the number of pairs of a device and credentials the guard holds a count or a cooldown for.</summary>
	/// <value>The number of entries in the table.</value>
	internal int TrackedEntries
	{
		get
		{
			lock (_gate)
			{
				return _entries.Count;
			}
		}
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> is <see langword="null"/>.</exception>
	public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(attempt);

		AttemptKey key = new(attempt.Operation.Identity, attempt.CredentialFingerprint);
		bool lockedOut;
		lock (_gate)
		{
			lockedOut = _entries.TryGetValue(key, out Entry? entry) && IsLocked(entry, _time.GetTimestamp());
		}

		if (lockedOut)
		{
			// After the lock, and never throwing: the guard never throws for an attempt.
			_telemetry.Record(LockoutEvents.Refused);
			return ValueTask.FromResult(_lockedOut);
		}

		return ValueTask.FromResult(_allowed);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> or <paramref name="outcome"/> is <see langword="null"/>.</exception>
	public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentNullException.ThrowIfNull(outcome);

		AttemptKey key = new(attempt.Operation.Identity, attempt.CredentialFingerprint);
		if (outcome.Result == ConnectionAttemptResult.Connected)
		{
			lock (_gate)
			{
				_ = _entries.Remove(key);
			}
		}
		else if (outcome.Result == ConnectionAttemptResult.Failed && outcome.IsDeviceRefusal)
		{
			LockoutEvents events;
			lock (_gate)
			{
				events = RecordRefusal(key);
			}

			// After the lock, and never throwing: the count is already made.
			_telemetry.Record(events);
		}

		return ValueTask.CompletedTask;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="device"/> is <see langword="null"/>, empty or whitespace.</exception>
	public bool Reset(string device)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(device);

		// The identity of a device is built trimmed, so the device that is named here is trimmed the same way.
		string identity = device.Trim();
		lock (_gate)
		{
			AttemptKey[] keys = [.. _entries.Keys.Where(key => string.Equals(key.Identity, identity, StringComparison.OrdinalIgnoreCase))];
			foreach (AttemptKey key in keys)
			{
				_ = _entries.Remove(key);
			}

			return keys.Length > 0;
		}
	}

	/// <summary>Gets the number of consecutive refusals the guard holds for a pair.</summary>
	/// <param name="identity">The identity of the device.</param>
	/// <param name="fingerprint">The fingerprint of the credentials.</param>
	/// <returns>The count, or zero when the guard holds nothing for the pair.</returns>
	internal int RefusalsOf(string identity, string fingerprint)
	{
		lock (_gate)
		{
			return _entries.TryGetValue(new AttemptKey(identity, fingerprint), out Entry? entry) ? entry.Refusals : 0;
		}
	}

	// Called with the lock held. A pair is locked while its count is at the limit and the cooldown has not passed since the count reached it.
	private bool IsLocked(Entry entry, long now) => entry.Refusals >= _maxRefusals && _time.GetElapsedTime(entry.LockedAt, now) < _cooldown;

	// Called with the lock held. Answers what to record: the lock that this refusal started, the entry that was replaced, the pair that was not counted (and whether that begins an episode of a full table).
	private LockoutEvents RecordRefusal(AttemptKey key)
	{
		long now = _time.GetTimestamp();
		if (_entries.TryGetValue(key, out Entry? entry))
		{
			// A refusal that arrives during the cooldown belongs to an attempt that was allowed before the limit was reached: it neither counts nor extends the cooldown.
			return IsLocked(entry, now) ? LockoutEvents.None : Count(entry, now);
		}

		LockoutEvents events = LockoutEvents.None;
		if (_entries.Count >= _capacity)
		{
			if (!MakeRoom(now))
			{
				events = LockoutEvents.Untracked;
				if (!_overflowing)
				{
					events |= LockoutEvents.UntrackedBegan;
					_overflowing = true;
				}

				return events;
			}

			events = LockoutEvents.Replaced;
		}

		_overflowing = false;
		Entry created = new();
		events |= Count(created, now);
		_entries.Add(key, created);
		return events;
	}

	// Called with the lock held. The count never runs past the limit, and the cooldown starts, or starts again, whenever the count is at the limit: that is a lock.
	private LockoutEvents Count(Entry entry, long now)
	{
		entry.Touched = ++_sequence;
		entry.CountedAt = now;
		entry.Refusals = Math.Min(entry.Refusals + 1, _maxRefusals);
		if (entry.Refusals >= _maxRefusals)
		{
			entry.LockedAt = now;
			return LockoutEvents.Locked;
		}

		return LockoutEvents.None;
	}

	// Called with the lock held. Removes the entry that was counted longest ago among those that have not been counted for at least one cooldown; when there is none nothing is removed and the new pair is not counted. An entry in a cooldown is never
	// among them: the cooldown starts at the moment of the refusal that was counted last, so while it lasts the entry was counted less than one cooldown ago.
	private bool MakeRoom(long now)
	{
		AttemptKey victim = default;
		long oldest = long.MaxValue;
		bool found = false;
		foreach (KeyValuePair<AttemptKey, Entry> pair in _entries)
		{
			Entry entry = pair.Value;
			if (_time.GetElapsedTime(entry.CountedAt, now) >= _cooldown && entry.Touched < oldest)
			{
				victim = pair.Key;
				oldest = entry.Touched;
				found = true;
			}
		}

		return found && _entries.Remove(victim);
	}

	/// <summary>The state of one pair: the number of consecutive refusals, the moment the count reached the limit and the order in which the pair was counted.</summary>
	private sealed class Entry
	{
		/// <summary>Gets or sets the number of consecutive refusals by the device, at most the limit.</summary>
		/// <value>The count.</value>
		internal int Refusals { get; set; }

		/// <summary>Gets or sets the timestamp at which the count last reached the limit.</summary>
		/// <value>A timestamp of the <see cref="TimeProvider"/> of the guard; meaningful only while <see cref="Refusals"/> is at the limit.</value>
		internal long LockedAt { get; set; }

		/// <summary>Gets or sets the timestamp at which the pair was last counted.</summary>
		/// <value>A timestamp of the <see cref="TimeProvider"/> of the guard; a pair that was not counted for a cooldown has been idle, and may be replaced by a new pair when the table is full.</value>
		internal long CountedAt { get; set; }

		/// <summary>Gets or sets the order in which the pair was counted.</summary>
		/// <value>A number that grows with every refusal that is counted; the pair with the smallest one was counted least recently.</value>
		internal long Touched { get; set; }
	}

	/// <summary>The key of an entry: the device, compared ignoring case, and the fingerprint of the credentials, compared exactly.</summary>
	/// <param name="identity">The identity of the device.</param>
	/// <param name="fingerprint">The fingerprint of the credentials.</param>
	internal readonly struct AttemptKey(string identity, string fingerprint) : IEquatable<AttemptKey>
	{
		/// <summary>Gets the identity of the device.</summary>
		/// <value>The identity.</value>
		internal string Identity { get; } = identity;

		/// <summary>Gets the fingerprint of the credentials.</summary>
		/// <value>The fingerprint.</value>
		internal string Fingerprint { get; } = fingerprint;

		/// <inheritdoc/>
		public bool Equals(AttemptKey other) => string.Equals(Identity, other.Identity, StringComparison.OrdinalIgnoreCase) && string.Equals(Fingerprint, other.Fingerprint, StringComparison.Ordinal);

		/// <inheritdoc/>
		public override bool Equals(object? obj) => obj is AttemptKey other && Equals(other);

		/// <inheritdoc/>
		public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Identity), StringComparer.Ordinal.GetHashCode(Fingerprint));

		/// <inheritdoc/>
		public override string ToString() => nameof(AttemptKey);
	}
}
