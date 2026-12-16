// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;
using GoldBull.NetTiller.Core.Transport;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Records that an operation on this session failed or was interrupted, so the session closes without the graceful logout.</summary>
	/// <param name="exception">The failure.</param>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Callers that wrap a session call it for every failure they see; it can be repeated. A failure that the engine itself judged from a complete reply does not change the state.
	/// The call only marks the session: it does not abort the transport, so a caller can still run a cleanup on the session after it reported a failure.
	/// </remarks>
	public void NoteOperationFailure(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		if (ReferenceEquals(Volatile.Read(ref _shellSafeFailure), exception))
		{
			return;
		}

		if (_state.Poison())
		{
			NetTillerLog.SessionPoisoned(_logger, DeviceType, exception.GetType().Name);
		}
	}

	/// <summary>Records a failure the session cannot vouch for the shell after, and aborts the transport: the session gives up on the operation it was running.</summary>
	/// <param name="exception">The failure.</param>
	/// <remarks>
	/// A failure that the engine itself judged from a complete reply changes nothing and aborts nothing. The abort does not depend on whether this call is the one that poisoned the session: a session that
	/// a caller marked earlier still aborts when its own operation fails later. A driver that restores a setting of the device in its cleanup (<see cref="DeviceDriver.CleanupRestoresDeviceSettings"/>) keeps the
	/// connection: the session is poisoned, and the abort is left to the bounded close.
	/// </remarks>
	private void GiveUp(Exception exception)
	{
		if (ReferenceEquals(Volatile.Read(ref _shellSafeFailure), exception))
		{
			return;
		}

		NoteOperationFailure(exception);

		// The cleanup of a driver that restores a setting of the device runs on this connection when the session closes; the bounded close aborts it if it hangs.
		if (!_driver.CleanupRestoresDeviceSettings)
		{
			AbortTransport();
		}
	}

	/// <summary>Aborts the transport of this session, at most once.</summary>
	private void AbortTransport()
	{
		if (Interlocked.Exchange(ref _aborted, 1) == 0)
		{
			TryAbort(_transport, _logger, DeviceType);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "An abort must never throw: a transport that fails to abort is logged and ignored, and the failure that made the session give up stays the one the caller sees.")]
	private static void TryAbort(IDeviceTransport transport, ILogger logger, string deviceType)
	{
		if (transport is not IAbortableTransport abortable)
		{
			return;
		}

		try
		{
			abortable.Abort();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			NetTillerLog.IgnoredFailure(logger, ex, deviceType);
		}
	}

	/// <summary>Closes the session: logs out when the state of the shell is known, then closes the transport within its bound.</summary>
	/// <returns>A task that completes when the session is closed. It never throws.</returns>
	/// <remarks>
	/// <para>A second call returns at once.</para>
	/// <para>
	/// A close that finds an operation running refuses new operations at once, waits for the running one for up to half of <see cref="DeviceConnectionOptions.SessionCloseTimeout"/>, and then cancels it and gives it a
	/// tenth of the timeout to let go of the connection. The cleanup of the driver starts only after the operation let go, so the two never use the connection at the same time, and it gets what is left of one timeout.
	/// An operation that never lets go has the transport aborted and a warning logged. See <see cref="DeviceSession"/> for the whole sequence.
	/// </para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: cleanup and close failures are logged and ignored.")]
	public async ValueTask DisposeAsync()
	{
		if (!_state.TryBeginClose(out bool wasBusy))
		{
			return;
		}

		// One timeout bounds the wait for a running operation, the grace after cancelling it, and the cleanup together.
		long started = _context.TimeProvider.GetTimestamp();
		OperationHandover handover = wasBusy ? await DrainOperationAsync().ConfigureAwait(false) : OperationHandover.Quiet;

		// What the session writes from here on is the end of the record: the mode exits and the logout are recorded even when writes are not.
		_recorder?.BeginFinal();
		try
		{
			if (handover is OperationHandover.Stuck)
			{
				// The operation still uses the connection, so the session neither reads nor writes: cutting the connection also frees a call the operation is blocked in.
				NetTillerLog.OperationIgnoredClose(_logger, TranscriptSessionId ?? _options.SessionId ?? Guid.Empty, DeviceType);
				AbortTransport();
			}
			else if (_transport.IsAlive)
			{
				if (_state.IsPoisoned && !_driver.CleanupRestoresDeviceSettings)
				{
					NetTillerLog.CleanupSkipped(_logger, DeviceType);
					if (handover is OperationHandover.Interrupted)
					{
						// An operation that swallowed its cancellation did not give up by itself.
						AbortTransport();
					}
				}
				else
				{
					// Bounded like the close of the transport, so that a device that stops answering cannot hold the caller (and its device slot) for the length of a read timeout.
					TimeSpan remaining = _closer.Limit - _context.TimeProvider.GetElapsedTime(started);
					using CancellationTokenSource limit = new(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, _context.TimeProvider);
					_context.DefaultSettle = _driver.Platform.Timing.ModeCheckSettle;
					if (handover is OperationHandover.Interrupted)
					{
						await FindPromptAfterInterruptionAsync(limit.Token).ConfigureAwait(false);
					}

					await _driver.CleanupAsync(_context, limit.Token).ConfigureAwait(false);
				}
			}
		}
		catch (Exception ex)
		{
			NetTillerLog.CleanupFailed(_logger, ex, DeviceType);
		}

		// Never throws and is bounded: a close that blocks in the carrier is abandoned after SessionCloseTimeout, so the caller (and the device slot it holds) is released.
		// The blocked close keeps its thread, so the abort frees what it never reached.
		if (!await CloseTransportAsync(_transport, _closer, _logger, DeviceType).ConfigureAwait(false))
		{
			AbortTransport();
		}

		// The sent lines that the session remembered hold secrets, and nothing is read from this connection any more.
		_context.ForgetSentLines();

		// Closing the transcript is bounded like closing the transport, so that a store that hangs cannot keep the caller (and its device slot).
		if (_recorder is { } recorder)
		{
			_ = await _closer.RunAsync(() => recorder.DisposeAsync().AsTask()).ConfigureAwait(false);
		}

		// An operation that never let go has linked to the token already; one that is about to start is refused by the state. A callback of the cancellation that still runs (it blocks) keeps the source undisposed.
		if (_cancelling is null or { IsCompleted: true })
		{
			_closing.Dispose();
		}

		_state.Close();
	}

	/// <summary>Closes a transport that no session took over (the device type has no driver, or the session cannot be built), and aborts it when the close is abandoned.</summary>
	/// <param name="transport">The transport.</param>
	/// <param name="options">The connection options, which hold the close limit.</param>
	/// <param name="logger">The logger.</param>
	private static async ValueTask CloseUnusedTransportAsync(IDeviceTransport transport, DeviceConnectionOptions options, ILogger logger)
	{
		// Bounded like every other close: this path holds the device slot too.
		if (!await CloseTransportAsync(transport, new BoundedCloser(options), logger, options.DeviceType).ConfigureAwait(false))
		{
			TryAbort(transport, logger, options.DeviceType);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a failing transport close is logged and ignored.")]
	private static async ValueTask<bool> CloseTransportAsync(IDeviceTransport transport, BoundedCloser closer, ILogger logger, string deviceType) =>
		await closer.RunAsync(async () =>
		{
			try
			{
				await transport.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				NetTillerLog.TransportCloseFailed(logger, ex, deviceType);
			}
		}).ConfigureAwait(false);
}
