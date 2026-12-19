// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.Core.Engine;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

internal sealed partial class NetTillerClient
{
	/// <summary>Takes the slots of a call, closing the idle pooled sessions of the device first when a call that never uses the pool is refused because they hold the slots.</summary>
	/// <param name="kind">The kind of the call.</param>
	/// <param name="device">The device the call is for.</param>
	/// <param name="slots">How many slots the call needs.</param>
	/// <param name="leaseTtl">How long the lease lasts without renewal, or <see langword="null"/> for the default.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the slots and for the closes. Cancelling it ends the wait at once and leaves the closes to finish on their own, each bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/>.</param>
	/// <returns>A task that returns the lease.</returns>
	/// <exception cref="DeviceBusyException">No slot became free within <see cref="NetTillerOptions.SessionAcquireTimeout"/>, after the idle pooled sessions of the device were closed when there were any.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <remarks>
	/// <para>
	/// <b>Policy.</b> A call of a kind that takes part in the pool (<see cref="IsPoolable"/>), and a call for a device without an idle pooled session, take the slots with the usual wait. Otherwise the client first asks without
	/// waiting. If the slots are free it takes them and closes nothing. If it is refused, an idle pooled session of the device may hold the slots, so the client closes the idle pooled sessions of the device, whatever their
	/// credentials, and asks once more with the usual wait. A session that a pooled call is using is not idle and is never closed; neither are the idle sessions of another device. The sessions are closed through the pool
	/// (<see cref="SessionPoolEviction.DeviceSlot"/>), so the pool instruments and the log of the pool report each close once. This is the policy the pool applies to its own calls when they find no usable session.
	/// </para>
	/// <para>
	/// <b>Why ask first, without waiting.</b> Asking with the usual wait and closing the idle sessions only after a refusal would work, but it would make every such call wait up to
	/// <see cref="NetTillerOptions.SessionAcquireTimeout"/> for a slot that an idle session never gives up, and the refusal would count as a busy rejection in the lease check of the health. Closing the idle sessions before
	/// every such call, with no question asked, would close sessions that a free slot makes unnecessary. The question is marked as a probe (<see cref="DeviceLeaseRequest.IsProbe"/>), which the health counters do not count.
	/// </para>
	/// <para>
	/// <b>Failure policy.</b> The request asks its coordinator what to do when a lease store behind it cannot be reached (<see cref="FailurePolicyOf"/>): a call that only reads continues under the limit of the local process, and every
	/// other call is refused. A coordinator that keeps its leases in the process has no store to lose and ignores the policy.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	private async ValueTask<DeviceLease> AcquireLeaseAsync(DeviceOperationKind kind, ResolvedDevice device, int slots, TimeSpan? leaseTtl, CancellationToken cancellationToken)
	{
		DeviceLeaseRequest request = new()
		{
			Key = device.Identity,
			Slots = slots,
			Capacity = _options.MaxConcurrentSessionsPerDevice,
			WaitTimeout = _options.SessionAcquireTimeout,
			Ttl = leaseTtl ?? DeviceLeaseRequest.DefaultTtl,
			FailurePolicy = FailurePolicyOf(kind),
		};

		if (_pool is not null && !IsPoolable(kind) && _pool.HasIdleSessionsOf(device.Identity))
		{
			try
			{
				return await _leases.AcquireAsync(request with { WaitTimeout = TimeSpan.Zero, IsProbe = true }, cancellationToken).ConfigureAwait(false);
			}
			catch (DeviceBusyException)
			{
				await _pool.CloseIdleSessionsOfAsync(device.Identity).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}

		return await _leases.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets what a lease coordinator that keeps its leases in a store does when the store cannot be reached: the
	/// operations that only read (a configuration read, a probe, a detection of the device type) continue under the limit
	/// of the local process, and every other operation is refused, because it can change the device.</summary>
	/// <remarks>A command is refused too, as it can be any command; so is a session that the caller opens and holds, and an operation of the caller's own, whose effect the client cannot know.</remarks>
	private static DeviceLeaseFailurePolicy FailurePolicyOf(DeviceOperationKind kind) =>
		kind is DeviceOperationKind.GetConfig or DeviceOperationKind.TestConnection or DeviceOperationKind.DetectDeviceType
			? DeviceLeaseFailurePolicy.FailOpen
			: DeviceLeaseFailurePolicy.FailClosed;

	/// <summary>Gets whether the session of an operation may be kept for the next call: the operations that send commands
	/// or configuration lines and leave the shell where they found it. Every other operation (a caller-defined operation, a
	/// probe, a configuration read, a file transfer, a detection) never shares a session.</summary>
	private static bool IsPoolable(DeviceOperationKind kind) => kind is DeviceOperationKind.SendCommand or DeviceOperationKind.SendCommands or DeviceOperationKind.SendConfig;

	/// <summary>Runs an operation on a pooled session (or on a new one the pool keeps), and gives the session back: kept when the operation ended well and the session can serve another call, closed otherwise.</summary>
	/// <remarks>A call that the session write gate refused before it wrote anything (the refusal reports
	/// <see cref="DeviceStateImpact.None"/> and left a denial on the context of the call) ended well as far as the session
	/// is concerned: nothing was sent, so the session is kept, and a stream of refused writes is not a stream of logins. A
	/// command of a batch that is refused after earlier commands ran (the session notes the commands it sent, see
	/// <see cref="DeviceSession.HasSentCommands"/>) reports <see cref="DeviceStateImpact.Unknown"/> and is kept as well:
	/// the commands that ran ended at their prompt, as those of a batch that completes do, and the refused one wrote
	/// nothing. The pool still closes a session that cannot serve another call.</remarks>
	private async Task<T> RunPooledAsync<T>(
		IPooledSessions pool,
		DeviceOperationContext context,
		ResolvedDevice device,
		DeviceConnectionOptions connection,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		PoolKey key = pool.KeyOf(device, connection);
		PooledSession pooled = await pool.AcquireAsync(key, token => AcquireAndConnectAsync(context, device, connection, token), cancellationToken).ConfigureAwait(false);
		bool succeeded = false;
		try
		{
			T result = await RunOnSessionAsync(pooled.Session, connection, context, enable, body, cancellationToken).ConfigureAwait(false);
			succeeded = true;
			return result;
		}
		catch (DeviceUnsupportedException refusal) when (context.DenialReasonCode is not null && (refusal.DeviceStateImpact == DeviceStateImpact.None || pooled.Session.HasSentCommands))
		{
			succeeded = true;
			throw;
		}
		finally
		{
			await pool.ReleaseAsync(pooled, succeeded).ConfigureAwait(false);
		}
	}

	/// <summary>Closes a pooled session and releases its device slot: the close delegate of the pool.</summary>
	private ValueTask ClosePooledAsync(PooledSession pooled) => ReleaseAsync(pooled.Lease, pooled.Session, pooled.Key.DeviceType);

	private async Task<DeviceProbeResult> ProbeAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, long start, CancellationToken cancellationToken)
	{
		(DeviceLease lease, DeviceSession session) = await AcquireAndConnectAsync(context, device, connection, cancellationToken).ConfigureAwait(false);
		try
		{
			string prompt = await session.FindPromptAsync(cancellationToken).ConfigureAwait(false);
			DeviceConnectionDetails? details = session.ConnectionDetails;
			if (_logger is not null)
			{
				NetTillerLog.ProbeCompleted(_logger, NetTillerTagValues.DeviceType(device.DeviceType), connected: true, NetTillerTelemetryNames.OUTCOME_SUCCESS);
			}

			return new DeviceProbeResult
			{
				Connected = true,
				Host = device.Host,
				Port = device.Port,
				DeviceType = device.DeviceType,
				Prompt = session.Emit(prompt),
				ServerVersion = details?.ServerVersion,
				HostKeyName = details?.HostKeyName,
				HostKeyFingerprintSha256 = details?.HostKeyFingerprintSha256,
				Duration = _timeProvider.GetElapsedTime(start),
			};
		}
		finally
		{
			await ReleaseAsync(lease, session, device.DeviceType).ConfigureAwait(false);
		}
	}

	/// <summary>Takes the lease of the device and opens the session, as one connect operation of the telemetry (a probe and an open are a connect as a whole, so they add none of their own).</summary>
	private async Task<(DeviceLease Lease, DeviceSession Session)> AcquireAndConnectAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, CancellationToken cancellationToken, TimeSpan? leaseTtl = null)
	{
		using NetTillerOperationScope? scope = context.Kind is DeviceOperationKind.TestConnection or DeviceOperationKind.Open
			? null
			: _telemetry.StartOperation(NetTillerOperation.Connect, ConnectContext(device), _logger);
		DeviceLease? lease = null;
		try
		{
			lease = await AcquireLeaseAsync(context.Kind, device, slots: 1, leaseTtl, cancellationToken).ConfigureAwait(false);
			DeviceSession session = await ConnectAsync(context, device, connection, scope, cancellationToken).ConfigureAwait(false);
			_telemetry.SessionOpened(device.DeviceType);
			if (session.TranscriptSessionId is { } sessionId)
			{
				scope?.SessionOpened(sessionId);
			}

			scope?.Succeeded();
			return (lease, session);
		}
		catch (Exception ex)
		{
			scope?.Failed(ex, _failureClassifier, context.FailureSecrets);
			if (lease is not null)
			{
				await lease.DisposeAsync().ConfigureAwait(false);
			}

			throw;
		}
	}

	/// <summary>Opens the session: one plain call by default, repeated after a transient failure when <see cref="IConnectRetryPolicy.MaxAttempts"/> is above one. Every attempt is asked of the connection guards first.</summary>
	private Task<DeviceSession> ConnectAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, NetTillerOperationScope? scope, CancellationToken cancellationToken)
	{
		Func<CancellationToken, Task<DeviceSession>> attempt = Guarded(context, device, connection, ConnectionPurpose.Session, Math.Max(_connectRetry.MaxAttempts, 1), token => ConnectSessionAsync(connection, token));
		return _connectRetry.MaxAttempts <= 1
			? attempt(cancellationToken)
			: ConnectRetryLoop.RunAsync(_connectRetry, _timeProvider, attempt, ConnectRetryLoop.CreateObserver(_connectRetry, _telemetry, device.DeviceType, scope?.Activity, _logger, cancellationToken), cancellationToken);
	}

	// The redaction of the output is put on the session itself as well as on the options, so that a session factory that makes options of its own still gives sessions that hand out redacted text.
	private Task<DeviceSession> ConnectSessionAsync(DeviceConnectionOptions connection, CancellationToken cancellationToken) =>
		_outputRedaction is { } redaction ? ConnectRedactedAsync(connection, redaction, cancellationToken) : _sessions.ConnectAsync(connection, cancellationToken);

	private async Task<DeviceSession> ConnectRedactedAsync(DeviceConnectionOptions connection, ConfigRedaction redaction, CancellationToken cancellationToken)
	{
		DeviceSession session = await _sessions.ConnectAsync(connection, cancellationToken).ConfigureAwait(false);

		// A factory that makes options of its own can give the session a recording, which gets the text as printed: such a session is closed and not handed out.
		if (session.TranscriptSessionId is not null)
		{
			await session.DisposeAsync().ConfigureAwait(false);
			throw new DeviceUnsupportedException(NetTillerOptionsValidator.RECORDING_WITH_REDACTION_MESSAGE);
		}

		session.RedactOutputWith(redaction);
		return session;
	}

	// The connection guards of the container run here, in the client and not in the session factory, so that they also guard a factory that the application replaced, and see what the factory never sees: the device key, the credential
	// domain, the actor and the number of the attempt. The delegate that comes back makes one attempt each time it is called (the connect retry calls it once for every attempt, and the number counts them); without a guard it is the
	// connect itself, and nothing is allocated for the guards.
	private Func<CancellationToken, Task<T>> Guarded<T>(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, ConnectionPurpose purpose, int maxAttempts, Func<CancellationToken, Task<T>> connect)
	{
		if (_connectionGuards is not { } guards)
		{
			return connect;
		}

		PolicyContext operation = PolicyContext.From(context);
		string fingerprint = CredentialFingerprints.Of(device, connection);
		int number = 0;
		return token => guards.ConnectAsync(new ConnectionAttempt { Operation = operation, Number = ++number, MaxAttempts = maxAttempts, Purpose = purpose, CredentialFingerprint = fingerprint }, connect, token);
	}

	// A connect that is not repeated: attempt 1 of 1, as the connection of a transfer is.
	private Task<T> ConnectOnceAsync<T>(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, ConnectionPurpose purpose, Func<CancellationToken, Task<T>> connect, CancellationToken cancellationToken) =>
		Guarded(context, device, connection, purpose, maxAttempts: 1, connect)(cancellationToken);

	// The session serves the operation for the duration of the body: the slot shows it the context of this call (the actor above all), and is cleared on every path, including a failure and a cancellation, before a pooled session
	// is given back, so a pooled session never shows the next call the actor of this one.
	private static async Task<T> RunOnSessionAsync<T>(
		DeviceSession session,
		DeviceConnectionOptions connection,
		DeviceOperationContext context,
		bool enable,
		Func<DeviceSession, CancellationToken, Task<T>> body,
		CancellationToken cancellationToken)
	{
		session.BeginOperation(context);
		try
		{
			if (enable && !string.IsNullOrEmpty(connection.PrivilegedModeSecret) && session.SupportsEnableMode)
			{
				_ = await session.EnableAsync(cancellationToken).ConfigureAwait(false);
			}

			return await body(session, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			// A cancelled or failed operation may have interrupted a command: the session decides (see DeviceSession.IsShellStateKnown) whether its disposal still logs out gracefully or closes the
			// connection at once.
			session.NoteOperationFailure(ex);
			throw;
		}
		finally
		{
			session.EndOperation(context);
		}
	}
}
