// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// Asks a quiet peer whether it is still there, and drops the connection when it stops answering.
/// </summary>
/// <remarks>
/// <para>
/// A keepalive is a global request under a name the peer does not know, so any answer, a failure included, shows that
/// it is alive. It is sent only when nothing arrived from the peer for the interval.
/// </para>
/// <para>
/// Specification: RFC 4254 section 4; RFC 4251 section 6.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "It releases its timer when the connection ends.")]
internal sealed class SshKeepalive
{
	// The domain is a placeholder until the project chooses the domain of its private names, which happens before the
	// first release.
	private const string NAME = "keepalive@placeholder.invalid";

	private readonly ISshConnection _connection;
	private readonly SshActivityCarrier _activity;
	private readonly TimeSpan _interval;
	private readonly int _mostMissed;
	private readonly TimeProvider _clock;
	private readonly ILogger? _logger;
	private readonly Lock _gate = new();
	private ITimer? _timer;
	private long _armed;
	private TimeSpan _delay;
	private long _readWhenAsked;
	private bool _asked;
	private int _missed;

	private SshKeepalive(ISshConnection connection, SshActivityCarrier activity, TimeSpan interval, int mostMissed, TimeProvider clock, ILogger? logger)
	{
		_logger = logger;
		_connection = connection;
		_activity = activity;
		_interval = interval;
		_mostMissed = mostMissed;
		_clock = clock;
	}

	/// <summary>Watches a connection until it ends.</summary>
	public static void Start(ISshConnection connection, SshActivityCarrier activity, TimeSpan interval, int mostMissed, TimeProvider clock, ILogger? logger)
	{
		SshKeepalive keepalive = new(connection, activity, interval, mostMissed, clock, logger);

		lock (keepalive._gate)
		{
			keepalive._timer = clock.CreateTimer(
				static state => ((SshKeepalive)state!).Due(),
				keepalive,
				Timeout.InfiniteTimeSpan,
				Timeout.InfiniteTimeSpan);
			keepalive.Arm(interval);
		}

		_ = connection.Closed.ContinueWith(_ => keepalive.Stop(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
	}

	private void Arm(TimeSpan delay)
	{
		_armed = _clock.GetTimestamp();
		_delay = delay;
		_timer!.Change(delay, Timeout.InfiniteTimeSpan);
	}

	private void Stop()
	{
		lock (_gate)
		{
			_timer?.Dispose();
			_timer = null;
		}
	}

	private void Due()
	{
		lock (_gate)
		{
			if (_timer is null)
			{
				return;
			}

			// How long before this call was due the peer was last heard. What arrives after that does not put it off.
			long heard = _activity.LastRead;
			TimeSpan quiet = _delay - _clock.GetElapsedTime(_armed, heard);

			if (quiet > TimeSpan.Zero && quiet < _interval)
			{
				_asked = false;
				_missed = 0;
				TimeSpan left = _interval - _clock.GetElapsedTime(heard);
				Arm(TimeSpan.FromMilliseconds(Math.Max(1, left.TotalMilliseconds)));

				return;
			}

			_missed = _asked && _activity.Reads == _readWhenAsked ? _missed + 1 : 0;

			if (_missed >= _mostMissed)
			{
				_timer.Dispose();
				_timer = null;
				_ = Task.Run(EndAsync);

				return;
			}

			_asked = true;
			_readWhenAsked = _activity.Reads;
			Arm(_interval);
			_ = Task.Run(AskAsync);
		}
	}

	private async Task AskAsync()
	{
		try
		{
			await _connection.SendGlobalRequestAsync(new SshRequest(NAME, default, WantReply: true)).ConfigureAwait(false);
		}
		catch (SshException)
		{
			// The connection ended, which whoever uses it learns for itself.
		}
	}

	private async Task EndAsync()
	{
		SshClientLog.KeepaliveLost(_logger, _mostMissed);

		try
		{
			// A connection that can be dropped is: a disconnect message would reach nobody now, and one that arrived later
			// would say that this side ended the connection on purpose, where the network lost it.
			if (_connection is ISshDroppableConnection droppable)
			{
				await droppable.DropAsync().ConfigureAwait(false);
			}
			else
			{
				await _connection.DisconnectAsync(SshDisconnectReason.ConnectionLost, "The peer stopped answering.").ConfigureAwait(false);
			}
		}
		catch (SshException)
		{
			// It had ended already.
		}
	}
}
