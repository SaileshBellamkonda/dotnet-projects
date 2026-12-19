// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the bucket of an attempt is chosen by the experimental protocol it names

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// The connection guard that limits the attempts for a device with a token bucket: one bucket for each credential domain, site and device, and for each endpoint protocol of a device beside the one of its command line, refilled by the clock it is given.
/// </summary>
/// <remarks>
/// <para>
/// <b>The arithmetic is whole numbers.</b> A bucket holds a whole count of tokens and the time up to which its refill is accounted, both in timestamps of the clock. When it is looked at, the time that has passed since then is divided by the refill interval: the quotient
/// is the number of tokens that came back (up to the burst), and the remainder is kept, so a part of an interval is never lost and never counted twice. While a bucket is full it earns nothing: its time is moved to now each time it is looked at, so the next token comes
/// one whole interval after the one that was taken, not earlier.
/// </para>
/// <para>
/// <b>One lock, no waiting.</b> The table and every bucket are guarded by one lock that is held for a few operations on memory and never across a call that waits, so a question is answered at once, on the thread that asked. The clock is read inside the lock, so a question
/// that waited for the lock never counts from a time that is older than the question before it. The guard is a singleton shared by all callers.
/// </para>
/// <para>
/// <b>The search of a full table.</b> The cost of a question is that of a dictionary lookup, except when the table is full and a device without a bucket asks: then the table is searched for the buckets that are full again (see <see cref="TokenBucketOptions.MaxKeys"/>), which takes
/// time in proportion to its size. A search that finds no room remembers the first time at which any bucket can be full (the time up to which its refill is counted plus the time its missing tokens need, kept inside the range of a timestamp), and until that time a device without a
/// bucket is refused at once, without a search, so a run of new devices cannot make the lock expensive for the devices that have a bucket. What can make a bucket full sooner than that time (a token that is given back, a bucket that is counted from a new time after the clock went back) forgets it,
/// so the next new device searches again. A bucket that is not full is never dropped.
/// </para>
/// <para>
/// <b>The clock.</b> A clock that goes back is not trusted: a bucket that finds the clock earlier than the time up to which it is counted is counted from the new time, so it neither earns the distance the clock went back nor waits for the clock to catch up. The refill interval is rounded up to a
/// whole number of ticks, so a clock that ticks less often than the interval never refills faster than it is set to.
/// </para>
/// <para>
/// <b>It fails closed.</b> Whatever the guard cannot decide (the function that finds the site throws, whatever it throws: it is not given the token of the caller, so even a cancellation that it ends with is a failure of the function) is a refusal with the reason code <see cref="FAILED_CODE"/>, which is all it says: no message, device or credential is in a decision. The cancellation of the caller is not a refusal: it is checked first, before anything that can fail runs, and reaches the caller as it is.
/// </para>
/// </remarks>
internal sealed class TokenBucketGuard : IConnectionGuard
{
	/// <summary>The reason code of an attempt that is refused because the bucket of the device is empty.</summary>
	internal const string EXHAUSTED_CODE = "ratelimit.exhausted";

	/// <summary>The reason code of an attempt that is refused because the table of buckets is full of buckets that are in use.</summary>
	internal const string SATURATED_CODE = "ratelimit.saturated";

	/// <summary>The reason code of an attempt that is refused because the guard failed.</summary>
	internal const string FAILED_CODE = "ratelimit.failed";

	private static readonly ConnectionGuardDecision _allowed = ConnectionGuardDecision.Allow();

	private readonly Lock _gate = new();

	private readonly Dictionary<BucketKey, Bucket> _buckets = [];

	private readonly TimeProvider _time;

	private readonly TokenBucketTelemetry _telemetry;

	private readonly Func<PolicyContext, string?>? _siteOf;

	// The size and the rate of the buckets, and of those of the protocols that have their own.
	private readonly Limits _limits;

	private readonly Dictionary<string, Limits> _protocolLimits = new(StringComparer.OrdinalIgnoreCase);

	private readonly int _maxKeys;

	// How many times the table was searched for buckets that are full again.
	private int _sweeps;

	// Whether the last device without a bucket that met a full table was refused: the message of a saturated table is written when this turns from false to true, once for each episode. It turns false again when a device without a bucket is admitted.
	private bool _saturated;

	// While the clock is before this time no bucket in a full table can be full, so a search would find nothing: the first time at which one can be, as the last search that found no room saw it; the smallest value when it is not known.
	private long _noSweepBefore = long.MinValue;

	/// <summary>Initializes a new instance of the <see cref="TokenBucketGuard"/> class.</summary>
	/// <param name="options">The validated options; they are read once.</param>
	/// <param name="time">The clock the buckets are refilled by.</param>
	/// <param name="rejected">The counter of refusals, or <see langword="null"/> for a guard that counts nothing.</param>
	/// <param name="logger">The logger of the message of a saturated table, or <see langword="null"/> for none.</param>
	/// <param name="protocols">The sizes and rates of the buckets of endpoint protocols, read once, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
	internal TokenBucketGuard(TokenBucketOptions options, TimeProvider time, Counter<long>? rejected, ILogger? logger = null, TokenBucketProtocolOptions? protocols = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(time);

		_telemetry = new TokenBucketTelemetry(rejected, logger, options.MaxKeys);

		_time = time;
		_siteOf = options.SiteOf;
		_maxKeys = options.MaxKeys;
		_limits = LimitsOf(options.Burst, options.RefillInterval, time);
		foreach ((string protocol, TokenBucketProtocolLimit own) in protocols?.PerProtocol ?? Enumerable.Empty<KeyValuePair<string, TokenBucketProtocolLimit>>())
		{
			_protocolLimits[protocol] = LimitsOf(own.Burst ?? options.Burst, own.RefillInterval ?? options.RefillInterval, time);
		}
	}

	/// <summary>Gets the number of buckets that are kept.</summary>
	/// <value>The number of keys in the table; never more than the limit of the options.</value>
	internal int TrackedKeys
	{
		get
		{
			lock (_gate)
			{
				return _buckets.Count;
			}
		}
	}

	/// <summary>Gets how many times the table was searched for buckets that are full again.</summary>
	/// <value>The number of searches that ran; a question that was refused without a search is not counted.</value>
	internal int Sweeps
	{
		get
		{
			lock (_gate)
			{
				return _sweeps;
			}
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A guard that cannot decide must refuse the attempt with fixed text and never reveal why; an exhausted process is not caught, and the cancellation of the caller is checked before anything that can fail runs.")]
	public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		cancellationToken.ThrowIfCancellationRequested();

		string? rejection;
		bool saturationBegan = false;
		try
		{
			rejection = Take(KeyOf(attempt), out saturationBegan);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
			rejection = FAILED_CODE;
		}

		if (rejection is null)
		{
			return ValueTask.FromResult(_allowed);
		}

		// After the lock and outside the try above, and it never throws: a listener of the meter or a logger that fails must not change the reason of the refusal that was decided.
		_telemetry.Rejected(saturationBegan);
		return ValueTask.FromResult(ConnectionGuardDecision.Deny(rejection));
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A guard must not throw while it learns how an attempt ended; a failure to find the bucket leaves nothing to give back.")]
	public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentNullException.ThrowIfNull(outcome);

		// Only an attempt that was never made gives its token back: the device may have been contacted by any other.
		if (outcome.Result == ConnectionAttemptResult.NotAttempted)
		{
			try
			{
				Refund(KeyOf(attempt));
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}

		return ValueTask.CompletedTask;
	}

	// The key of the attempt: its credential domain, its site (none when the host has no function for it or it answers nothing, an empty text or white space) and its device. The function runs again when the attempt ends, so it must answer the same for the same attempt.
	private BucketKey KeyOf(ConnectionAttempt attempt)
	{
		PolicyContext operation = attempt.Operation;
		string? site = _siteOf?.Invoke(operation);
		return new BucketKey(operation.CredentialDomain, string.IsNullOrWhiteSpace(site) ? null : site, operation.Identity, attempt.Protocol);
	}

	// Takes a token for the key; answers null when it was taken, else the reason code of the refusal. The flag says that the refusal is the first for a full table since a device without a bucket was last admitted.
	private string? Take(BucketKey key, out bool saturationBegan)
	{
		saturationBegan = false;
		lock (_gate)
		{
			long now = _time.GetTimestamp();
			if (_buckets.TryGetValue(key, out Bucket? bucket))
			{
				Refill(bucket, now);
			}
			else
			{
				if (_buckets.Count >= _maxKeys && !MakeRoom(now))
				{
					saturationBegan = !_saturated;
					_saturated = true;
					return SATURATED_CODE;
				}

				_saturated = false;
				Limits limits = key.Protocol is { } protocol && _protocolLimits.TryGetValue(protocol, out Limits own) ? own : _limits;
				bucket = new Bucket(limits, now);
				_buckets.Add(key, bucket);
			}

			if (bucket.Tokens < 1)
			{
				return EXHAUSTED_CODE;
			}

			bucket.Tokens--;
			return null;
		}
	}

	// Gives a token back to the bucket of the key, if the table still has it, and never above the burst. The count is not brought up to date first: tokens that come back later are added by the next look at the bucket, and the sum is the same.
	private void Refund(BucketKey key)
	{
		lock (_gate)
		{
			if (_buckets.TryGetValue(key, out Bucket? bucket) && bucket.Tokens < bucket.Limits.Burst)
			{
				bucket.Tokens++;

				// The bucket is fuller than the last search saw it, so it can be full sooner than that search knew.
				_noSweepBefore = long.MinValue;
			}
		}
	}

	// Brings the bucket up to date: whole intervals that passed give a token each, up to the burst, and the rest of an interval is kept. A full bucket earns nothing, so its time moves to now.
	private void Refill(Bucket bucket, long now)
	{
		long elapsed = now - bucket.Stamp;
		if (elapsed < 0)
		{
			// The clock went back: count from the new time, so the bucket neither earns the distance nor waits for the clock to catch up, and forget when the table was last known to have no full bucket, because this one is now full sooner.
			bucket.Stamp = now;
			_noSweepBefore = long.MinValue;
			return;
		}

		(int burst, long interval) = bucket.Limits;
		if (bucket.Tokens < burst && elapsed >= interval)
		{
			long returned = elapsed / interval;
			bucket.Tokens = Math.Min(burst, bucket.Tokens + returned);
			bucket.Stamp += returned * interval;
		}

		if (bucket.Tokens >= burst)
		{
			bucket.Stamp = now;
		}
	}

	// Drops every bucket that is full again, which cannot be told from a bucket that was never made, and tells whether that made room. A table in which no bucket can be full yet is not searched: the last search that found no room knows the first time at which one can be.
	private bool MakeRoom(long now)
	{
		if (now < _noSweepBefore)
		{
			return false;
		}

		_sweeps++;
		long earliest = long.MaxValue;
		foreach (KeyValuePair<BucketKey, Bucket> entry in _buckets)
		{
			Refill(entry.Value, now);
			if (entry.Value.Tokens >= entry.Value.Limits.Burst)
			{
				_ = _buckets.Remove(entry.Key);
			}
			else
			{
				earliest = Math.Min(earliest, FullAt(entry.Value));
			}
		}

		if (_buckets.Count < _maxKeys)
		{
			_noSweepBefore = long.MinValue;
			return true;
		}

		_noSweepBefore = earliest;
		return false;
	}

	// The time at which a bucket that is not used again is full: the time up to which its refill is counted plus the time its missing tokens need, kept inside the range of a timestamp.
	private static long FullAt(Bucket bucket)
	{
		Int128 full = (Int128)bucket.Stamp + ((Int128)(bucket.Limits.Burst - bucket.Tokens) * bucket.Limits.IntervalStamps);
		return full > long.MaxValue ? long.MaxValue : (long)full;
	}

	// The refill interval in timestamps of the clock, rounded up: a clock that ticks less often than the interval must not refill faster than it is set to. It is at least one, because the interval is at least a millisecond and a tick is at most a second.
	private static Limits LimitsOf(int burst, TimeSpan refill, TimeProvider time) =>
		new(burst, (long)((((Int128)refill.Ticks * time.TimestampFrequency) + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond));

	// The size of a bucket and the timestamps of the clock in which one token comes back.
	private readonly record struct Limits(int Burst, long IntervalStamps);

	// The tokens of one key, its limits and the time up to which their refill is accounted, in timestamps of the clock. It starts full.
	private sealed class Bucket(Limits limits, long stamp)
	{
		public Limits Limits { get; } = limits;

		public long Tokens { get; set; } = limits.Burst;

		public long Stamp { get; set; } = stamp;
	}
}
