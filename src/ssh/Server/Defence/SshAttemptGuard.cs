// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Server.Defence;

/// <summary>
/// The attempt guard a server uses unless another is chosen; it keeps its state in memory.
/// </summary>
/// <remarks>
/// <para>
/// It applies the lockout and account delay settings of <see cref="SshServerDefenceOptions"/> as
/// <see cref="ISshAttemptGuard"/> describes them. A source is an IPv4 address or an IPv6 prefix; an attempt without an
/// IP address counts for its account alone. Account names are compared without case and kept as hashes, so that their
/// length costs nothing.
/// </para>
/// <para>
/// When the bound is reached, what has waited longest since its latest failure is dropped, and a lock only when
/// nothing else is left and a source needs its place.
/// </para>
/// <para>
/// Specification: RFC 4252 section 4.
/// </para>
/// </remarks>
public sealed class SshAttemptGuard : ISshAttemptGuard
{
	private readonly Lock _gate = new();
	private readonly Dictionary<Key, LinkedListNode<Entry>> _entries = [];

	// Ordered by the latest failure, so that the oldest is first.
	private readonly LinkedList<Entry> _counting = [];

	// Ordered by when they were locked; all locks last as long, so the first ends first.
	private readonly LinkedList<Entry> _locked = [];

	private readonly TimeProvider _time;
	private int _failures;
	private TimeSpan _window;
	private TimeSpan _duration;
	private int _accountFailures;
	private TimeSpan _accountDelay;
	private int _maximumEntries;
	private int _prefixLength;

	/// <summary>Initializes a new instance of the <see cref="SshAttemptGuard"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="timeProvider">The clock of the windows and locks; the system clock when <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshAttemptGuard(SshServerDefenceOptions options, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		_time = timeProvider ?? TimeProvider.System;
		_failures = options.LockoutFailures;
		_window = options.LockoutWindow;
		_duration = options.LockoutDuration;
		_accountFailures = options.AccountFailureThreshold;
		_accountDelay = options.AccountDelay;
		_maximumEntries = options.MaximumTrackedEntries;
		_prefixLength = options.IPv6SourcePrefixLength;
	}

	/// <summary>Takes other limits over, keeping what was counted and locked.</summary>
	internal void Update(SshServerDefenceOptions options)
	{
		lock (_gate)
		{
			_failures = options.LockoutFailures;
			_window = options.LockoutWindow;
			_duration = options.LockoutDuration;
			_accountFailures = options.AccountFailureThreshold;
			_accountDelay = options.AccountDelay;
			_maximumEntries = options.MaximumTrackedEntries;
			_prefixLength = options.IPv6SourcePrefixLength;
		}
	}

	/// <summary>Gets how many sources and accounts have failures or a lock remembered.</summary>
	/// <value>Never more than <see cref="SshServerDefenceOptions.MaximumTrackedEntries"/>.</value>
	public int TrackedEntries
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
	public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		cancellationToken.ThrowIfCancellationRequested();
		Key? source = SourceKey(attempt.RemoteEndPoint);
		Key? account = AccountKey(attempt.UserName);

		lock (_gate)
		{
			Forget();

			if (source is Key from && _entries.TryGetValue(from, out LinkedListNode<Entry>? node) && node.List == _locked)
			{
				return ValueTask.FromResult(new SshAttemptVerdict(false, TimeSpan.Zero));
			}

			bool slowed = account is Key named && _entries.TryGetValue(named, out LinkedListNode<Entry>? counted)
				&& Recent(counted.Value) > _accountFailures;

			return ValueTask.FromResult(new SshAttemptVerdict(true, slowed ? _accountDelay : TimeSpan.Zero));
		}
	}

	/// <inheritdoc/>
	public ValueTask RecordAsync(SshAuthenticationAttempt attempt, SshServerAuthenticationDecision outcome, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		cancellationToken.ThrowIfCancellationRequested();

		// A success clears nothing: one good credential would otherwise let a source go on guessing others.
		if (outcome != SshServerAuthenticationDecision.Rejected)
		{
			return ValueTask.CompletedTask;
		}

		Key? source = SourceKey(attempt.RemoteEndPoint);
		Key? account = AccountKey(attempt.UserName);

		lock (_gate)
		{
			Forget();

			// The account first, and never at the cost of the source of this attempt, or a full table would forget a
			// source each time it tried a name it had not tried.
			if (account is Key named)
			{
				_ = Fail(named, _accountFailures + 1L, spared: source);
			}

			if (source is Key from && Fail(from, _failures, spared: null) is { } node && node.Value.Failures.Count >= _failures)
			{
				node.Value.Failures.Clear();
				node.Value.LockedAt = _time.GetTimestamp();
				_counting.Remove(node);
				_locked.AddLast(node);
			}
		}

		return ValueTask.CompletedTask;
	}

	private static Key? AccountKey(string? userName) =>
		string.IsNullOrEmpty(userName)
			? null
			// Without case, as some systems take their account names; two that differ in it alone share a delay.
			: new Key(null, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userName.ToUpperInvariant()))));

	private Key? SourceKey(EndPoint? remoteEndPoint) =>
		SshSourceAddress.Of(remoteEndPoint, _prefixLength) is IPAddress address ? new Key(address, null) : null;

	// Counts a failure and keeps no more of them than the limit needs; null for a locked one or one there is no room for.
	private LinkedListNode<Entry>? Fail(Key key, long kept, Key? spared)
	{
		if (_entries.TryGetValue(key, out LinkedListNode<Entry>? node))
		{
			if (node.List == _locked)
			{
				return null;
			}

			_counting.Remove(node);
		}
		else if (_entries.Count < _maximumEntries || MakeRoom(forSource: key.Source is not null, spared))
		{
			node = new LinkedListNode<Entry>(new Entry(key));
			_entries.Add(key, node);
		}
		else
		{
			return null;
		}

		_counting.AddLast(node);
		node.Value.Failures.Enqueue(_time.GetTimestamp());

		while (node.Value.Failures.Count > kept)
		{
			_ = node.Value.Failures.Dequeue();
		}

		_ = Recent(node.Value);

		return node;
	}

	private bool MakeRoom(bool forSource, Key? spared)
	{
		LinkedListNode<Entry>? oldest = _counting.First;

		if (oldest is not null && oldest.Value.Key == spared)
		{
			oldest = oldest.Next;
		}

		oldest ??= forSource ? _locked.First : null;

		if (oldest is null)
		{
			return false;
		}

		Drop(oldest);

		return true;
	}

	// Drops the failures that have left the window and counts the rest.
	private int Recent(Entry entry)
	{
		while (entry.Failures.TryPeek(out long first) && _time.GetElapsedTime(first) >= _window)
		{
			_ = entry.Failures.Dequeue();
		}

		return entry.Failures.Count;
	}

	// Ended locks and entries without a failure in the window; both lists have them at the front.
	private void Forget()
	{
		while (_locked.First is { } locked && _time.GetElapsedTime(locked.Value.LockedAt) >= _duration)
		{
			Drop(locked);
		}

		while (_counting.First is { } counting && Recent(counting.Value) == 0)
		{
			Drop(counting);
		}
	}

	private void Drop(LinkedListNode<Entry> node)
	{
		node.List!.Remove(node);
		_ = _entries.Remove(node.Value.Key);
	}

	private readonly record struct Key(IPAddress? Source, string? Account);

	private sealed class Entry(Key key)
	{
		public Key Key => key;

		public Queue<long> Failures { get; } = new();

		public long LockedAt { get; set; }
	}
}
