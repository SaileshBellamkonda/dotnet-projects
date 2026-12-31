// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Connection;

// The idle limits of a connection and of its channels. Activity is the opening of a channel, data either way and a
// channel request that is sent or has a handler; global requests, their replies and requests nobody handles are not,
// so that keepalives hold nothing open. While something is held, as for a decision that is pending, the connection does
// not end as idle. One timer serves all, and is set again only when it fires.
// Specification: none (GoldBull design).
public sealed partial class SshConnection
{
	// A timer takes no more.
	private static readonly TimeSpan LongestTimer = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	// What a channel that was just closed is given to go out before the connection ends for the same silence.
	private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(1);

	private readonly TimeProvider _time;
	private readonly TimeSpan? _connectionIdle;
	private readonly TimeSpan? _channelIdle;
	private readonly TimeSpan? _forwardingIdle;
	private ITimer? _idle;
	private long _lastActive;
	private long _lastAllowed;
	private int _holding;
	private TimeSpan _longestHold;

	/// <summary>
	/// Keeps the connection from ending as idle until what is returned is disposed, as while a decision about a channel or
	/// a request is pending.
	/// </summary>
	/// <param name="longest">How long beyond the idle limit holds may keep the connection, not negative.</param>
	/// <returns>The hold, which starts no idle limit again unless it is told that what was pending is allowed.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="longest"/> is negative.</exception>
	/// <remarks>
	/// <para>
	/// However holds are taken and allowed, a connection without activity ends no later than
	/// <see cref="SshLimits.ConnectionIdleTimeout"/> plus <paramref name="longest"/> after its last activity, the largest
	/// one given. The idle limits of the channels are not held. Safe to call from several threads.
	/// </para>
	/// <para>
	/// Specification: none (GoldBull design).
	/// </para>
	/// </remarks>
	public ISshIdleHold HoldIdle(TimeSpan longest)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(longest, TimeSpan.Zero);

		lock (Gate)
		{
			_holding++;
			_longestHold = longest > _longestHold ? longest : _longestHold;
		}

		return new IdleHold(this);
	}

	/// <summary>Notes that something happened, on a channel or before there is one. The caller holds the lock.</summary>
	internal void Active(SshChannel? channel)
	{
		if (_idle is null)
		{
			return;
		}

		_lastActive = _time.GetTimestamp();

		if (channel is not null)
		{
			channel.LastActive = _lastActive;
		}
	}

	private static TimeSpan Earlier(TimeSpan first, TimeSpan second) => first < second ? first : second;

	private void WatchIdle()
	{
		// The limit of a forwarded channel is never above that of the others, so it says whether any channel has one.
		if (_connectionIdle is null && _forwardingIdle is null)
		{
			return;
		}

		lock (Gate)
		{
			_lastActive = _time.GetTimestamp();
			TimeSpan first = Earlier(_connectionIdle ?? LongestTimer, _forwardingIdle ?? LongestTimer);
			_idle = _time.CreateTimer(
				static state => ((SshConnection)state!).EndIdle(),
				this,
				Earlier(first, LongestTimer),
				Timeout.InfiniteTimeSpan);
		}
	}

	private void EndIdle()
	{
		lock (Gate)
		{
			if (_end is not null || _idle is null)
			{
				return;
			}

			// A channel opened from here on has the whole limit, so this is early enough for it.
			TimeSpan next = Earlier(_forwardingIdle ?? LongestTimer, LongestTimer);
			bool closed = false;

			if (_forwardingIdle is not null)
			{
				foreach (SshChannel channel in _channels.Values.Where(static channel => channel.IsInUse).ToArray())
				{
					if ((channel.IsForwarding ? _forwardingIdle : _channelIdle) is not TimeSpan ofChannel)
					{
						continue;
					}

					TimeSpan left = ofChannel - _time.GetElapsedTime(channel.LastActive);

					if (left > TimeSpan.Zero)
					{
						next = Earlier(next, left);
					}
					else
					{
						channel.Close();
						closed = true;
					}
				}
			}

			if (_connectionIdle is TimeSpan ofConnection)
			{
				TimeSpan left = ofConnection - _time.GetElapsedTime(Math.Max(_lastActive, _lastAllowed));

				if (left <= TimeSpan.Zero && _holding > 0)
				{
					// Looked at again shortly, since a hold that ends says nothing to the timer.
					left = CloseTime;
				}

				// Neither a hold nor what one allowed lasts beyond this, however they follow one another.
				left = Earlier(left, ofConnection + _longestHold - _time.GetElapsedTime(_lastActive));

				if (left <= TimeSpan.Zero && !closed)
				{
					// Not here: ending the connection runs what handlers registered, which must not run under the lock.
					_ = Task.Run(() => DisconnectAsync(SshDisconnectReason.ByApplication, "The connection was idle.").AsTask());

					return;
				}

				next = Earlier(next, left > TimeSpan.Zero ? left : CloseTime);
			}

			_idle.Change(next, Timeout.InfiniteTimeSpan);
		}
	}

	private sealed class IdleHold(SshConnection connection) : ISshIdleHold
	{
		[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The connection is its owner's to dispose; this only lets go of it.")]
		private SshConnection? _connection = connection;
		private volatile bool _allowed;

		public void Allow() => _allowed = true;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _connection, null) is { } held)
			{
				lock (held.Gate)
				{
					held._holding--;

					if (_allowed)
					{
						held._lastAllowed = held._time.GetTimestamp();
					}
				}
			}
		}
	}
}
