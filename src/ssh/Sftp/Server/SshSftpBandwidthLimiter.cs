// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// A limiter in the memory of one server.
/// </summary>
/// <remarks>
/// <para>
/// Each limit is a schedule: bytes move it on by the time they take at the limit, and a transfer waits until the schedule
/// reaches it. A first transfer is given the burst allowance and no more. After it, time between two transfers is made up,
/// up to a tenth of a second or the time the burst allowance takes, whichever is longer, so that a late timer or the time
/// a client needs between two requests does not slow it below its limit; no more unused time than that is saved up.
/// Nothing is kept for a user without a session once their schedule has passed.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="timeProvider">The clock; <see langword="null"/> for that of the system.</param>
public sealed class SshSftpBandwidthLimiter(TimeProvider? timeProvider = null) : ISshSftpBandwidthLimiter
{
	// A wait can be made in pieces, so that none is longer than a timer can be set for.
	private static readonly TimeSpan _longestWait = TimeSpan.FromDays(1);

	private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Schedule> _users = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public ISshSftpBandwidthSession Open(string userName, SshSftpBandwidth bandwidth)
	{
		ArgumentNullException.ThrowIfNull(userName);
		Schedule? user = null;

		if (bandwidth.BytesPerSecondPerUser is not null)
		{
			lock (_gate)
			{
				Forget(_time.GetTimestamp());

				if (!_users.TryGetValue(userName, out user))
				{
					user = new Schedule();
					_users.Add(userName, user);
				}

				user.Sessions++;
			}
		}

		return new Session(this, user, bandwidth);
	}

	// Under the gate.
	private void Forget(long now)
	{
		foreach ((string name, Schedule schedule) in _users)
		{
			if (schedule.Sessions == 0 && schedule.Due <= now - schedule.Allowance - Tolerance)
			{
				_ = _users.Remove(name);
			}
		}
	}

	// The time between two transfers that is made up.
	private long Tolerance => _time.TimestampFrequency / 10;

	private long Ticks(long bytes, long perSecond) =>
		(long)Math.Min(Math.Ceiling((double)bytes * _time.TimestampFrequency / perSecond), long.MaxValue / 4);

	/// <summary>Where one limit stands.</summary>
	private sealed class Schedule
	{
		/// <summary>Gets or sets when the bytes counted so far are through; <see langword="null"/> before the first.</summary>
		public long? Due { get; set; }

		public long Allowance { get; set; }

		public int Sessions { get; set; }
	}

	private sealed class Session(SshSftpBandwidthLimiter limiter, Schedule? user, SshSftpBandwidth bandwidth) : ISshSftpBandwidthSession
	{
		private readonly Schedule _own = new();
		private bool _ended;

		public async ValueTask WaitAsync(long bytes, CancellationToken cancellationToken = default)
		{
			if (bytes <= 0)
			{
				return;
			}

			TimeProvider time = limiter._time;
			long until = long.MinValue;

			lock (limiter._gate)
			{
				long now = time.GetTimestamp();

				if (bandwidth.BytesPerSecondPerSession is long session)
				{
					until = Count(_own, now, bytes, session);
				}

				if (user is not null && bandwidth.BytesPerSecondPerUser is long shared)
				{
					until = Math.Max(until, Count(user, now, bytes, shared));
				}
			}

			for (long now = time.GetTimestamp(); now < until; now = time.GetTimestamp())
			{
				// A timer counts whole milliseconds and drops the rest, so a shorter wait would end at once, again and again.
				double left = Math.Min(Math.Ceiling(time.GetElapsedTime(now, until).TotalMilliseconds), _longestWait.TotalMilliseconds);
				await Task.Delay(TimeSpan.FromMilliseconds(left), time, cancellationToken).ConfigureAwait(false);
			}
		}

		public void Dispose()
		{
			lock (limiter._gate)
			{
				if (!_ended && user is not null)
				{
					user.Sessions--;
				}

				_ended = true;
			}
		}

		// Under the gate.
		private long Count(Schedule schedule, long now, long bytes, long perSecond)
		{
			schedule.Allowance = limiter.Ticks(bandwidth.BurstBytes, perSecond);
			long from = schedule.Due is long due
				? Math.Max(due, now - Math.Max(schedule.Allowance, limiter.Tolerance))
				: now - schedule.Allowance;
			long through = from + limiter.Ticks(bytes, perSecond);
			schedule.Due = through;

			return through;
		}
	}
}
