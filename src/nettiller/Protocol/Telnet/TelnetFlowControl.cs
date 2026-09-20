// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The XON/XOFF flow control of a Telnet device, as the writes of the transport see it: after XOFF the writes wait for XON, for at most a safety limit.
/// </summary>
/// <remarks>
/// <para>
/// The receive loop reports what the device sent with <see cref="Hold"/> (XOFF) and <see cref="Release"/> (XON); a write calls <see cref="WaitWhileHeldAsync"/> before it takes the write gate, so a held
/// write never stands between the receive loop and the socket. The hold is not a count: a second XOFF while the output is held changes nothing, and one XON ends the hold.
/// </para>
/// <para>
/// <b>Safety limit.</b> A device that sends XOFF and never XON (or whose XON was lost) must not stop a session for ever, so a hold ends by itself once <c>limit</c> has passed since the XOFF. The time is read from
/// the <see cref="TimeProvider"/> of the connection, so a test advances a fake clock instead of waiting. <see cref="Close"/> ends the hold for good and wakes every waiting write.
/// </para>
/// <para>The members are safe to call from any thread.</para>
/// </remarks>
internal sealed class TelnetFlowControl
{
	private readonly Lock _gate = new();

	private readonly TimeProvider _timeProvider;

	private readonly TimeSpan _limit;

	private TaskCompletionSource? _released;

	private long _heldAt;

	private bool _closed;

	/// <summary>Initializes a new instance of the <see cref="TelnetFlowControl"/> class.</summary>
	/// <param name="timeProvider">The time source that measures the hold.</param>
	/// <param name="limit">The longest a hold lasts without an XON.</param>
	internal TelnetFlowControl(TimeProvider timeProvider, TimeSpan limit)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero);

		_timeProvider = timeProvider;
		_limit = limit;
	}

	/// <summary>Gets whether the device has asked for the output to stop and the limit has not passed.</summary>
	/// <value><see langword="true"/> from <see cref="Hold"/> until <see cref="Release"/>, <see cref="Close"/> or the end of the limit.</value>
	internal bool IsHeld
	{
		get
		{
			lock (_gate)
			{
				return _released is not null && !IsExpired();
			}
		}
	}

	/// <summary>Starts a hold, because the device sent XOFF.</summary>
	/// <remarks>Nothing changes when the output is already held, or after <see cref="Close"/>.</remarks>
	internal void Hold()
	{
		TaskCompletionSource? expired;
		lock (_gate)
		{
			if (_closed || (_released is not null && !IsExpired()))
			{
				return;
			}

			// A hold that ran out without a write noticing is replaced; the writes that wait on it look again.
			expired = _released;
			_released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_heldAt = _timeProvider.GetTimestamp();
		}

		_ = expired?.TrySetResult();
	}

	/// <summary>Ends the hold, because the device sent XON.</summary>
	internal void Release()
	{
		TaskCompletionSource? released;
		lock (_gate)
		{
			released = _released;
			_released = null;
		}

		_ = released?.TrySetResult();
	}

	/// <summary>Ends the hold for good and wakes every waiting write: the connection is closed.</summary>
	internal void Close()
	{
		lock (_gate)
		{
			_closed = true;
		}

		Release();
	}

	/// <summary>Waits until the output is not held.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <returns><see langword="true"/> when this call ended the hold because the limit passed without an XON; otherwise <see langword="false"/> (nothing was held, or XON or the close ended it).</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	internal async ValueTask<bool> WaitWhileHeldAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			TaskCompletionSource? released;
			TimeSpan remaining;
			lock (_gate)
			{
				released = _released;
				remaining = released is null ? TimeSpan.Zero : _limit - _timeProvider.GetElapsedTime(_heldAt);
			}

			if (released is null)
			{
				return false;
			}

			try
			{
				await released.Task.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, _timeProvider, cancellationToken).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				if (Expire(released))
				{
					return true;
				}
			}
		}
	}

	private bool IsExpired() => _limit - _timeProvider.GetElapsedTime(_heldAt) <= TimeSpan.Zero;

	// Ends the hold that the caller waited on, unless an XON or another write got there first.
	private bool Expire(TaskCompletionSource released)
	{
		lock (_gate)
		{
			if (!ReferenceEquals(_released, released))
			{
				return false;
			}

			_released = null;
		}

		_ = released.TrySetResult();
		return true;
	}
}
