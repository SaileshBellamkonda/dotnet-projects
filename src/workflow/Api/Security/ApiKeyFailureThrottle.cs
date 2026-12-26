// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// A bounded, in-memory sliding-window counter of the API keys that matched nothing, per client address and per key prefix.
/// </summary>
/// <remarks>
/// <para>
/// A bucket holds the instants of the failures that are still inside <see cref="ApiKeyFailureThrottleOptions.Window"/>, at most as many as the limit of its kind. The address bucket of an IPv6 address is its /64 prefix;
/// a <see langword="null"/> address is one shared bucket. The prefix bucket is named by an HMAC-SHA256 of the first <see cref="ApiKeyFailureThrottleOptions.KeyPrefixLength"/> characters of the key under a key that is
/// random per process, so neither a character of a key nor a hash that could be matched across processes is kept, and no secret is compared here: a lookup in a dictionary is a lookup of a hash.
/// </para>
/// <para>
/// The number of buckets never exceeds <see cref="ApiKeyFailureThrottleOptions.MaxTrackedEntries"/>: before a new bucket is added at the bound, the expired buckets are dropped, and then the least recently updated ones.
/// The type is safe for concurrent use; one lock guards the dictionary, which is short work on a path that only runs for a failed key.
/// </para>
/// </remarks>
internal sealed class ApiKeyFailureThrottle
{
	private readonly ApiKeyFailureThrottleOptions _options;

	private readonly TimeProvider _timeProvider;

	private readonly byte[] _hashKey = RandomNumberGenerator.GetBytes(32);

	private readonly Lock _gate = new();

	private readonly Dictionary<string, Bucket> _buckets = new(StringComparer.Ordinal);

	/// <summary>Initializes a new instance of the <see cref="ApiKeyFailureThrottle"/> class.</summary>
	/// <param name="options">The limits of the throttle. Must not be <see langword="null"/>.</param>
	/// <param name="timeProvider">The clock of the window. Must not be <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="timeProvider"/> is <see langword="null"/>.</exception>
	public ApiKeyFailureThrottle(ApiKeyFailureThrottleOptions options, TimeProvider timeProvider)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);

		_options = options;
		_timeProvider = timeProvider;
	}

	/// <summary>Gets the number of counters held in memory.</summary>
	/// <value>At most <see cref="ApiKeyFailureThrottleOptions.MaxTrackedEntries"/>.</value>
	public int TrackedCount
	{
		get
		{
			lock (_gate)
			{
				return _buckets.Count;
			}
		}
	}

	/// <summary>Asks whether a request that presents a key may go on to be checked.</summary>
	/// <param name="address">The client address, or <see langword="null"/> when it is not known.</param>
	/// <param name="presentedKey">The key the request presents.</param>
	/// <returns>The decision: allowed, or blocked with the time until the oldest counted failure leaves the window.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="presentedKey"/> is <see langword="null"/>.</exception>
	public ApiKeyThrottleDecision TryAcquire(IPAddress? address, string presentedKey)
	{
		ArgumentNullException.ThrowIfNull(presentedKey);

		if (!_options.Enabled)
		{
			return ApiKeyThrottleDecision.Allow;
		}

		string addressKey = AddressBucketKey(address);
		string prefixKey = PrefixBucketKey(presentedKey);
		long now = _timeProvider.GetUtcNow().UtcTicks;
		long window = _options.Window.Ticks;
		TimeSpan retryAfter = TimeSpan.Zero;
		bool blocked = false;

		lock (_gate)
		{
			blocked |= CheckBucket(addressKey, _options.MaxFailuresPerAddress, now, window, ref retryAfter);
			blocked |= CheckBucket(prefixKey, _options.MaxFailuresPerKeyPrefix, now, window, ref retryAfter);
		}

		return blocked ? new ApiKeyThrottleDecision(false, retryAfter) : ApiKeyThrottleDecision.Allow;
	}

	/// <summary>Counts a presented key that matched nothing.</summary>
	/// <param name="address">The client address, or <see langword="null"/> when it is not known.</param>
	/// <param name="presentedKey">The key the request presented.</param>
	/// <exception cref="ArgumentNullException"><paramref name="presentedKey"/> is <see langword="null"/>.</exception>
	public void RecordFailure(IPAddress? address, string presentedKey)
	{
		ArgumentNullException.ThrowIfNull(presentedKey);

		if (!_options.Enabled)
		{
			return;
		}

		string addressKey = AddressBucketKey(address);
		string prefixKey = PrefixBucketKey(presentedKey);
		long now = _timeProvider.GetUtcNow().UtcTicks;
		long window = _options.Window.Ticks;

		lock (_gate)
		{
			Record(addressKey, _options.MaxFailuresPerAddress, now, window);
			Record(prefixKey, _options.MaxFailuresPerKeyPrefix, now, window);
		}
	}

	/// <summary>Asks whether a request of an address may go on to be checked for one scope, such as one webhook.</summary>
	/// <param name="address">The client address, or <see langword="null"/> when it is not known.</param>
	/// <param name="scope">What is being tried. Failures of one scope never block another.</param>
	/// <returns>The decision.</returns>
	public ApiKeyThrottleDecision TryAcquireScope(IPAddress? address, string scope)
	{
		ArgumentNullException.ThrowIfNull(scope);

		if (!_options.Enabled)
		{
			return ApiKeyThrottleDecision.Allow;
		}

		long now = _timeProvider.GetUtcNow().UtcTicks;
		TimeSpan retryAfter = TimeSpan.Zero;

		lock (_gate)
		{
			return CheckBucket(ScopeBucketKey(address, scope), _options.MaxFailuresPerAddress, now, _options.Window.Ticks, ref retryAfter)
				? new ApiKeyThrottleDecision(false, retryAfter)
				: ApiKeyThrottleDecision.Allow;
		}
	}

	/// <summary>Counts a failure of an address for one scope.</summary>
	/// <param name="address">The client address, or <see langword="null"/> when it is not known.</param>
	/// <param name="scope">What was tried.</param>
	public void RecordScopeFailure(IPAddress? address, string scope)
	{
		ArgumentNullException.ThrowIfNull(scope);

		if (!_options.Enabled)
		{
			return;
		}

		long now = _timeProvider.GetUtcNow().UtcTicks;

		lock (_gate)
		{
			Record(ScopeBucketKey(address, scope), _options.MaxFailuresPerAddress, now, _options.Window.Ticks);
		}
	}

	private static string ScopeBucketKey(IPAddress? address, string scope) => $"s:{AddressBucketKey(address)}|{scope}";

	/// <summary>Names the bucket of a client address.</summary>
	/// <param name="address">The address, or <see langword="null"/>.</param>
	/// <returns>The name of the address bucket: the address, or the /64 prefix of an IPv6 address.</returns>
	private static string AddressBucketKey(IPAddress? address)
	{
		if (address is null)
		{
			return "a:";
		}

		if (address.IsIPv4MappedToIPv6)
		{
			address = address.MapToIPv4();
		}

		if (address.AddressFamily == AddressFamily.InterNetworkV6)
		{
			Span<byte> bytes = stackalloc byte[16];
			_ = address.TryWriteBytes(bytes, out _);
			return "a:" + Convert.ToHexString(bytes[..8]);
		}

		return "a:" + address;
	}

	/// <summary>Names the bucket of a key prefix by a keyed hash, never by the characters.</summary>
	/// <param name="presentedKey">The key the request presents.</param>
	/// <returns>The name of the prefix bucket.</returns>
	private string PrefixBucketKey(string presentedKey)
	{
		int length = Math.Min(presentedKey.Length, _options.KeyPrefixLength);
		byte[] prefix = Encoding.UTF8.GetBytes(presentedKey[..length]);
		return "p:" + Convert.ToHexString(HMACSHA256.HashData(_hashKey, prefix));
	}

	/// <summary>Checks one bucket against its limit; the caller holds the lock.</summary>
	/// <param name="key">The name of the bucket.</param>
	/// <param name="limit">The failures the bucket may hold.</param>
	/// <param name="now">The current time in ticks.</param>
	/// <param name="window">The window in ticks.</param>
	/// <param name="retryAfter">The longest delay of the buckets checked so far; raised when this bucket blocks.</param>
	/// <returns><see langword="true"/> when the bucket is at its limit.</returns>
	private bool CheckBucket(string key, int limit, long now, long window, ref TimeSpan retryAfter)
	{
		if (!_buckets.TryGetValue(key, out Bucket? bucket))
		{
			return false;
		}

		bucket.Expire(now, window);
		if (bucket.Count == 0)
		{
			_ = _buckets.Remove(key);
			return false;
		}

		if (bucket.Count < limit)
		{
			return false;
		}

		TimeSpan delay = TimeSpan.FromTicks(Math.Max(bucket.Oldest + window - now, TimeSpan.TicksPerSecond / 10));
		if (delay > retryAfter)
		{
			retryAfter = delay;
		}

		return true;
	}

	/// <summary>Adds a failure to one bucket, creating it within the bound; the caller holds the lock.</summary>
	/// <param name="key">The name of the bucket.</param>
	/// <param name="limit">The failures the bucket keeps.</param>
	/// <param name="now">The current time in ticks.</param>
	/// <param name="window">The window in ticks.</param>
	private void Record(string key, int limit, long now, long window)
	{
		if (!_buckets.TryGetValue(key, out Bucket? bucket))
		{
			MakeRoom(now, window);
			bucket = new Bucket();
			_buckets[key] = bucket;
		}

		bucket.Expire(now, window);
		bucket.Add(now, limit);
	}

	/// <summary>Frees room for one more bucket when the bound is reached: expired buckets first, then the least recently updated down to nine tenths of the bound.</summary>
	/// <param name="now">The current time in ticks.</param>
	/// <param name="window">The window in ticks.</param>
	private void MakeRoom(long now, long window)
	{
		if (_buckets.Count < _options.MaxTrackedEntries)
		{
			return;
		}

		string[] expired = [.. _buckets.Where(pair => pair.Value.IsExpired(now, window)).Select(static pair => pair.Key)];
		foreach (string key in expired)
		{
			_ = _buckets.Remove(key);
		}

		if (_buckets.Count < _options.MaxTrackedEntries)
		{
			return;
		}

		int target = Math.Max(0, (_options.MaxTrackedEntries * 9 / 10) - 1);
		string[] oldest = [.. _buckets.OrderBy(static pair => pair.Value.Newest).Take(_buckets.Count - target).Select(static pair => pair.Key)];
		foreach (string key in oldest)
		{
			_ = _buckets.Remove(key);
		}
	}

	/// <summary>The instants of the failures of one address or key prefix that are still inside the window.</summary>
	private sealed class Bucket
	{
		private readonly Queue<long> _failures = new();

		/// <summary>Gets the number of failures held.</summary>
		public int Count => _failures.Count;

		/// <summary>Gets the instant of the oldest failure held.</summary>
		public long Oldest => _failures.Peek();

		/// <summary>Gets the instant of the newest failure held, or zero when none.</summary>
		public long Newest { get; private set; }

		/// <summary>Drops the failures that left the window.</summary>
		/// <param name="now">The current time in ticks.</param>
		/// <param name="window">The window in ticks.</param>
		public void Expire(long now, long window)
		{
			while (_failures.Count > 0 && _failures.Peek() + window <= now)
			{
				_ = _failures.Dequeue();
			}
		}

		/// <summary>Determines whether every failure left the window.</summary>
		/// <param name="now">The current time in ticks.</param>
		/// <param name="window">The window in ticks.</param>
		/// <returns><see langword="true"/> when no failure is inside the window.</returns>
		public bool IsExpired(long now, long window) => _failures.Count == 0 || Newest + window <= now;

		/// <summary>Adds a failure, dropping the oldest when the bucket already keeps <paramref name="limit"/>.</summary>
		/// <param name="now">The instant of the failure in ticks.</param>
		/// <param name="limit">The failures the bucket keeps.</param>
		public void Add(long now, int limit)
		{
			if (_failures.Count >= limit)
			{
				_ = _failures.Dequeue();
			}

			_failures.Enqueue(now);
			Newest = now;
		}
	}
}

/// <summary>
/// The answer of <see cref="ApiKeyFailureThrottle.TryAcquire"/>.
/// </summary>
/// <param name="Allowed"><see langword="true"/> when the request may go on to be checked.</param>
/// <param name="RetryAfter">When blocked, the time until the oldest counted failure leaves the window; zero when allowed.</param>
internal readonly record struct ApiKeyThrottleDecision(bool Allowed, TimeSpan RetryAfter)
{
	/// <summary>Gets the decision of a request that is not blocked.</summary>
	public static ApiKeyThrottleDecision Allow { get; } = new(true, TimeSpan.Zero);
}
