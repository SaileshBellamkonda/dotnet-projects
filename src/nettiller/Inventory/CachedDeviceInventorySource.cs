// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory source that keeps the listing of another source for a while, so that the other source is not read on every call.
/// </summary>
/// <remarks>
/// <para>
/// A listing is served from memory while it is younger than <see cref="InventoryCacheOptions.TimeToLive"/>, with everything a detailed source reports about it. Callers that find it too old share one read of the inner
/// source. A caller that gives up does not end the read the others wait for; when the last one gives up, the read is cancelled, so that a source that never answers does not hold up every later caller.
/// </para>
/// <para>
/// When a read fails, the last listing is served, with <see cref="InventoryListing.IsStale"/> set and one warning in the log, until it is older than the time to live plus
/// <see cref="InventoryCacheOptions.MaxStale"/>. A refused credential is the exception: an <see cref="InventoryAuthenticationException"/>, also one that another exception wraps, drops the kept listing at once, and nothing
/// is served until a read succeeds again.
/// </para>
/// </remarks>
public sealed class CachedDeviceInventorySource : IDetailedDeviceInventorySource
{
	private readonly IDeviceInventorySource _inner;

	private readonly TimeSpan _timeToLive;

	private readonly TimeSpan _maxStale;

	private readonly TimeProvider _time;

	private readonly ILogger _logger;

	// Guards the fields below. Nothing is awaited and nothing is called out to while it is held.
	private readonly Lock _gate = new();

	private Kept? _kept;

	// Captured once, when the credential was refused. Capturing it again for each later caller would lengthen its stack trace every time.
	private ExceptionDispatchInfo? _refusal;

	private Read? _read;

	// How many reads have succeeded. A refusal is older than the credential's last proof when this moved while its read ran.
	private long _successes;

	private bool _isStale;

	/// <summary>
	/// Initializes a new instance of the <see cref="CachedDeviceInventorySource"/> class.
	/// </summary>
	/// <param name="inner">The source whose listing is kept. Its name becomes the name of this source.</param>
	/// <param name="options">The settings. They are read now; a later change has no effect.</param>
	/// <param name="timeProvider">The clock that the age of a listing is measured with, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <param name="logger">The logger for the warning about a stale listing, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">A time in <paramref name="options"/> is negative.</exception>
	public CachedDeviceInventorySource(IDeviceInventorySource inner, InventoryCacheOptions options, TimeProvider? timeProvider = null, ILogger<CachedDeviceInventorySource>? logger = null)
	{
		ArgumentNullException.ThrowIfNull(inner);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.TimeToLive, TimeSpan.Zero, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxStale, TimeSpan.Zero, nameof(options));

		_inner = inner;
		_timeToLive = options.TimeToLive;
		_maxStale = options.MaxStale;
		_time = timeProvider ?? TimeProvider.System;
		_logger = logger ?? NullLogger<CachedDeviceInventorySource>.Instance;
		Name = inner.Name;
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	/// <value>That of the inner source, so that a composite treats this source as the same server.</value>
	public InventoryServerIdentity? ServerIdentity => (_inner as IDetailedDeviceInventorySource)?.ServerIdentity;

	/// <summary>Gets when the listing that is kept was read from the inner source.</summary>
	/// <value>The time of the read, or <see langword="null"/> when no listing is kept: before the first read and after a refused credential.</value>
	public DateTimeOffset? LastRefreshedAt
	{
		get
		{
			lock (_gate)
			{
				return _kept?.ReadAt;
			}
		}
	}

	/// <summary>Gets whether the listing that is served is older than its time to live because a read failed.</summary>
	/// <value><see langword="true"/> while a stale listing is served.</value>
	public bool IsStale
	{
		get
		{
			lock (_gate)
			{
				return _isStale;
			}
		}
	}

	/// <inheritdoc/>
	/// <exception cref="InventoryAuthenticationException">The inner source refused the credential, now or on a read since which none has succeeded.</exception>
	/// <remarks>Without a listing to serve, the exception of the inner source is thrown as it is.</remarks>
	public async Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		lock (_gate)
		{
			if (_kept is not null && _time.GetElapsedTime(_kept.Timestamp) < _timeToLive)
			{
				return _kept.Listing;
			}
		}

		Outcome outcome = await ReadSharedAsync(cancellationToken).ConfigureAwait(false);
		if (outcome.Listing is not null)
		{
			return outcome.Listing;
		}

		outcome.Failure!.Throw();
		throw new UnreachableException();
	}

	/// <inheritdoc/>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		InventoryListing listing = await ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		foreach (DeviceInventoryEntry entry in listing.Entries)
		{
			cancellationToken.ThrowIfCancellationRequested();
			yield return entry;
		}
	}

	/// <summary>Reads the inner source now, whatever the age of the kept listing. A read that is already running is waited for instead of starting another.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the listing has been read.</returns>
	/// <exception cref="InventoryAuthenticationException">The inner source refused the credential.</exception>
	/// <remarks>A failed read throws, also when the listing kept from an earlier one is still served.</remarks>
	public async Task RefreshAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Outcome outcome = await ReadSharedAsync(cancellationToken).ConfigureAwait(false);
		outcome.Failure?.Throw();
	}

	private static InventoryAuthenticationException? FindRefusal(Exception exception)
	{
		if (exception is InventoryAuthenticationException refusal)
		{
			return refusal;
		}

		// A composite that could not read any source wraps the failures of all of them.
		IEnumerable<Exception> causes = exception is AggregateException aggregate ? aggregate.InnerExceptions : exception.InnerException is { } inner ? [inner] : [];
		return causes.Select(FindRefusal).FirstOrDefault(static found => found is not null);
	}

	// Joins the running read or starts one, and leaves it again. The last caller to leave a read that has not finished cancels it.
	private async Task<Outcome> ReadSharedAsync(CancellationToken cancellationToken)
	{
		Read read;
		lock (_gate)
		{
			if (_read is null)
			{
				_read = new Read { SuccessesAtStart = _successes };
				_read.Outcome = RunAsync(_read);
			}

			read = _read;
			read.Waiters++;
		}

		try
		{
			return await read.Outcome.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			bool abandoned;
			lock (_gate)
			{
				abandoned = --read.Waiters == 0 && ReferenceEquals(_read, read);
				if (abandoned)
				{
					_read = null;
				}
			}

			if (abandoned)
			{
				await read.Cancellation.CancelAsync().ConfigureAwait(false);
			}
		}
	}

	// Every caller gets the same outcome, and a read that was given up leaves no unobserved exception behind.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the source throws is handed to the callers of the read.")]
	private async Task<Outcome> RunAsync(Read read)
	{
		// The caller holds the lock and the inner source may answer at once, so the read starts on another turn.
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

		try
		{
			return Keep(read, await _inner.ReadListingAsync(read.Cancellation.Token).ConfigureAwait(false));
		}
		catch (Exception exception)
		{
			return Fail(read, exception);
		}
	}

	private Outcome Keep(Read read, InventoryListing listing)
	{
		lock (_gate)
		{
			// A read that was given up may answer late, after a newer one.
			if (ReferenceEquals(_read, read))
			{
				_read = null;
				_successes++;
				_kept = new Kept(listing, _time.GetTimestamp(), _time.GetUtcNow());
				_refusal = null;
				_isStale = false;
			}
		}

		return new Outcome(listing, null);
	}

	private Outcome Fail(Read read, Exception exception)
	{
		InventoryAuthenticationException? refusal = FindRefusal(exception);
		InventoryListing stale;
		lock (_gate)
		{
			// Nobody waits for a read that was given up, but its refusal counts, unless a read that succeeded since it started has shown the credential to be good.
			bool current = ReferenceEquals(_read, read);
			if (refusal is not null && (current || _successes == read.SuccessesAtStart))
			{
				_refusal = ExceptionDispatchInfo.Capture(refusal);
				_kept = null;
				_isStale = false;
			}

			if (!current)
			{
				return Failed(exception);
			}

			_read = null;

			// Until a read succeeds, the refusal stays the reason why there is nothing to serve.
			if (_refusal is not null)
			{
				return new Outcome(null, _refusal);
			}

			if (_kept is null)
			{
				return Failed(exception);
			}

			TimeSpan age = _time.GetElapsedTime(_kept.Timestamp);
			if (age < _timeToLive)
			{
				// A forced read failed; the listing is not old.
				return new Outcome(_kept.Listing, ExceptionDispatchInfo.Capture(exception));
			}

			// Subtracting instead of adding the limits cannot overflow.
			_isStale = _maxStale > TimeSpan.Zero && age - _timeToLive <= _maxStale;
			if (!_isStale)
			{
				return Failed(exception);
			}

			stale = _kept.Listing with { IsStale = true };
		}

		InventoryLog.ListingStale(_logger, Name);
		return new Outcome(stale, ExceptionDispatchInfo.Capture(exception));

		static Outcome Failed(Exception cause) => new(null, ExceptionDispatchInfo.Capture(cause));
	}

	// A listing and when it was read: the timestamp measures its age, the date is what a caller is told.
	private sealed record Kept(InventoryListing Listing, long Timestamp, DateTimeOffset ReadAt);

	// What a read gives its callers: a listing to serve, the failure of the read, or both when an old listing is served.
	private readonly record struct Outcome(InventoryListing? Listing, ExceptionDispatchInfo? Failure);

	// One read of the inner source and the callers that wait for it.
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A token source without a timer or a linked token holds nothing to dispose, and disposing it would race with the caller that cancels it.")]
	private sealed class Read
	{
		public CancellationTokenSource Cancellation { get; } = new();

		public Task<Outcome> Outcome { get; set; } = null!;

		public int Waiters { get; set; }

		public long SuccessesAtStart { get; init; }
	}
}
