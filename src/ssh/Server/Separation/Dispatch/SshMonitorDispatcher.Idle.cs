// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Connection;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// The idle limits, which the network process applies to the client's channels and which the monitor applies again to what it
// holds for them, since that process is not trusted. Activity is the opening of a stream, data either way and a request.
// A stream with no program and no forwarded connection holds nothing, and is left to the network process. Once something
// that runs only in that process was allowed, its traffic is not seen here, so the limit of the connection is left to it.
// A connection with a decision pending does not end as idle.
// Specification: none (GoldBull design).
internal sealed partial class SshMonitorDispatcher
{
	// What a channel that was just closed is given to go out before the connection ends for the same silence.
	private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(1);

	// A timer takes no more.
	private static readonly TimeSpan LongestTimer = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	private long _lastActive;
	private readonly Lock _holdGate = new();
	private int _holding;
	private long _lastAllowed;
	private TimeSpan _longestHold;
	private volatile bool _runsUnseen;

	private static TimeSpan Earlier(TimeSpan first, TimeSpan second) => first < second ? first : second;

	/// <summary>Keeps the connection from ending as idle until what is returned is disposed, as a connection does.</summary>
	public ISshIdleHold HoldIdle(TimeSpan longest)
	{
		lock (_holdGate)
		{
			_holding++;
			_longestHold = longest > _longestHold ? longest : _longestHold;
		}

		return new IdleHold(this);
	}

	// How long the connection still has, as in one process.
	private TimeSpan IdleLeft(TimeSpan limit)
	{
		lock (_holdGate)
		{
			long lastActive = Interlocked.Read(ref _lastActive);
			TimeSpan left = limit - _time.GetElapsedTime(Math.Max(lastActive, _lastAllowed));

			if (left <= TimeSpan.Zero && _holding > 0)
			{
				// Looked at again shortly, since a hold that ends says nothing to the wait.
				left = CloseTime;
			}

			return Earlier(left, limit + _longestHold - _time.GetElapsedTime(lastActive));
		}
	}

	// The caller has a stream, or none for what is not of one.
	private void Active(Held? held = null)
	{
		long now = _time.GetTimestamp();
		_ = Interlocked.Exchange(ref _lastActive, now);
		held?.Touch(now);
	}

	// Once, at the login; before it the authentication has a limit of its own.
	private void WatchIdle()
	{
		if (_host?.Settings.Limits is not { } limits)
		{
			return;
		}

		TimeSpan? channel = limits.ChannelIdleTimeout;
		// As in one process: the limit of a forwarded connection is never above that of the other channels.
		TimeSpan? forwarded = limits.ForwardingIdleTimeout is TimeSpan own ? Earlier(own, channel ?? own) : channel;
		TimeSpan? connection = limits.ConnectionIdleTimeout;

		if (forwarded is null && connection is null)
		{
			return;
		}

		Active();
		Track(IdleAsync(connection, channel, forwarded));
	}

	private async Task IdleAsync(TimeSpan? connection, TimeSpan? channel, TimeSpan? forwarded)
	{
		TimeSpan next = Earlier(Earlier(connection ?? LongestTimer, forwarded ?? LongestTimer), LongestTimer);

		while (true)
		{
			try
			{
				await Task.Delay(next, _time, _endingToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}

			// A stream opened from here on has the whole limit, so this is early enough for it.
			next = Earlier(forwarded ?? LongestTimer, LongestTimer);
			List<Held> idle = [];

			lock (_streamGate)
			{
				foreach ((uint id, Held held) in _streams)
				{
					bool forwarding = held.Program is null;

					if ((held.Program is { } program && !_authority.HasProgram(program)) || (forwarding ? forwarded : channel) is not TimeSpan limit)
					{
						continue;
					}

					TimeSpan left = limit - _time.GetElapsedTime(held.LastActive);

					if (left > TimeSpan.Zero)
					{
						next = Earlier(next, left);
					}
					else
					{
						_ = _streams.Remove(id);
						idle.Add(held);
					}
				}
			}

			// Each call closes its stream before it waits to send, so one that cannot be sent holds up no other.
			Task told = Task.WhenAll(idle.Select(static held => held.Channel.ExpireAsync().AsTask()));

			try
			{
				await told.WaitAsync(FarewellTime, _time, _endingToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (TimeoutException)
			{
				// A process that does not read is one the client can no longer be served through.
				await DisconnectAsync(SshDisconnectReason.ByApplication, "The network process does not read.").ConfigureAwait(false);

				return;
			}

			if (connection is TimeSpan ofConnection && !_runsUnseen)
			{
				TimeSpan left = IdleLeft(ofConnection);

				// As in one process: a channel just closed is given a moment to go out before the connection ends.
				if (left <= TimeSpan.Zero && idle.Count == 0)
				{
					await DisconnectAsync(SshDisconnectReason.ByApplication, "The connection was idle.").ConfigureAwait(false);

					return;
				}

				next = Earlier(next, left > TimeSpan.Zero ? left : CloseTime);
			}
			else if (connection is TimeSpan unseen)
			{
				next = Earlier(next, Earlier(unseen, LongestTimer));
			}
		}
	}

	private sealed class IdleHold(SshMonitorDispatcher dispatcher) : ISshIdleHold
	{
		[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The dispatcher is its owner's to dispose; this only lets go of it.")]
		private SshMonitorDispatcher? _dispatcher = dispatcher;
		private volatile bool _allowed;

		public void Allow() => _allowed = true;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _dispatcher, null) is { } held)
			{
				lock (held._holdGate)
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
