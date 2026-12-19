// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// An open session that a caller holds, together with the right to use the device (the slot, the fencing token) and the facilities that plugins offer on its connection.
/// </summary>
/// <remarks>
/// <para>
/// <b>Not the coordinator's lease.</b> <see cref="DeviceLease"/> (namespace <c>Connections</c>) is the right to hold slots of a device, granted by an <see cref="IDeviceLeaseCoordinator"/>. This type wraps one of those together
/// with the <see cref="DeviceSession"/> that uses the slot, so that the two are released together, in the right order, by one call. It is created by <see cref="INetTillerDeviceClient.OpenAsync"/> only.
/// </para>
/// <para>
/// <b>Ownership.</b> The caller owns the lease and disposes it on every path, including a cancelled operation and a failed one: until it is disposed the lease holds a slot of the device and an open connection.
/// <see cref="DisposeAsync"/> closes the session (bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/>), then disposes the facilities that were provided, then releases the slot. It never throws, it runs once, and a
/// second call from any thread returns at once. After the disposal, <see cref="Session"/> and <see cref="GetCapabilityAsync{T}"/> throw an <see cref="ObjectDisposedException"/>.
/// </para>
/// <para>
/// <b>A lost lease.</b> When the coordinator learns that the lease is no longer valid (a shared lease that could not be renewed), <see cref="LostToken"/> is cancelled, and the connection is cut at once: the session is aborted
/// without a logout, so an operation that is running fails and a later operation on a <see cref="DeviceSession"/> the caller kept fails with a connection error. From then on <see cref="Session"/> and
/// <see cref="GetCapabilityAsync{T}"/> throw a <see cref="DeviceConnectionException"/> with fixed text. The lease still has to be disposed, which closes what is left and releases the slot. Operations that should stop when the
/// lease is lost take a token linked with <see cref="LostToken"/>. The lease of the default, in-process coordinator cannot be lost.
/// </para>
/// <para>
/// <b>Governance.</b> The open is one operation for the filters of the client (<see cref="DeviceOperationKind.Open"/>). What the caller does with <see cref="Session"/> afterwards is not filtered again, exactly as the commands
/// of an operation of <see cref="INetTillerClient.ExecuteAsync{T}"/> are not: a filter sees the call that opens the session, and the caller who holds it is responsible for what it sends. The lease does not retain
/// the token that was passed to <see cref="INetTillerDeviceClient.OpenAsync"/>; cancelling it after the call returned changes nothing.
/// </para>
/// <para>
/// <b>Threads.</b> A session runs one operation at a time, so a lease is used by one caller at a time. <see cref="GetCapabilityAsync{T}"/> may be called from several threads, <see cref="DisposeAsync"/> from any.
/// Disposing the lease while an operation of the session still runs is safe: the session refuses new operations at once, lets the running one finish for up to half of
/// <see cref="NetTillerOptions.SessionCloseTimeout"/>, and cancels it after that (the token of the caller is not touched). The logout and the cleanup of the driver run only after the operation let go of the
/// connection; an operation that does not let go has the connection aborted instead.
/// </para>
/// </remarks>
public sealed class DeviceSessionLease : IDeviceLeaseHandle
{
	/// <summary>The fixed text of the exception that a lost lease throws.</summary>
	internal const string LOST_MESSAGE = "The device lease was lost, so its session was cut and can no longer be used.";

	private readonly DeviceSession _session;

	private readonly LeaseCapabilities _capabilities;

	private readonly Func<ValueTask> _releaseSlot;

	private readonly Action? _onLost;

	private CancellationTokenRegistration _lostRegistration;

	private int _lost;

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="DeviceSessionLease"/> class.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="identity">The identity of the device: the key of the coordinator's lease.</param>
	/// <param name="fenceToken">The fencing token of the coordinator's lease.</param>
	/// <param name="capabilities">The facilities of the lease.</param>
	/// <param name="releaseSlot">What releases the slot (and records that the session closed) after the session and the facilities are closed; it runs once.</param>
	/// <param name="onLost">What to do, once, when the lease is lost, besides cutting the session; or <see langword="null"/> for nothing.</param>
	/// <param name="lostToken">The token of the coordinator's lease that is cancelled when the lease is lost; the default token for a lease that cannot be lost.</param>
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	internal DeviceSessionLease(DeviceSession session, string identity, long fenceToken, LeaseCapabilities capabilities, Func<ValueTask> releaseSlot, Action? onLost = null, CancellationToken lostToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentException.ThrowIfNullOrWhiteSpace(identity);
		ArgumentNullException.ThrowIfNull(capabilities);
		ArgumentNullException.ThrowIfNull(releaseSlot);

		_session = session;
		Identity = identity;
		FenceToken = fenceToken;
		LostToken = lostToken;
		_capabilities = capabilities;
		_releaseSlot = releaseSlot;
		_onLost = onLost;

		// Registering last: a token that is already cancelled runs the callback at once, and it needs every field above.
		_lostRegistration = lostToken.CanBeCanceled ? lostToken.Register(OnLost) : default;
	}

	/// <summary>Gets the session the lease holds.</summary>
	/// <value>The open session. Operations on it are not filtered again (see the remarks of the class).</value>
	/// <exception cref="ObjectDisposedException">The lease is disposed.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost; the message is fixed text.</exception>
	public DeviceSession Session
	{
		get
		{
			ThrowIfUnusable();
			return _session;
		}
	}

	/// <summary>Gets the identity of the device.</summary>
	/// <value>The device key of the target when it has one, else <c>host:port</c>: the key under which the sessions of the device are counted. It names a device, so do not use it as a metric tag.</value>
	public string Identity { get; }

	/// <summary>Gets the fencing token of the lease.</summary>
	/// <value>A number that is greater than the token of every earlier grant for the same device, for a store that rejects a stale writer.</value>
	public long FenceToken { get; }

	/// <summary>Gets a token that is cancelled when the lease is lost.</summary>
	/// <value>A token that never fires for the lease of the in-process coordinator.</value>
	public CancellationToken LostToken { get; }

	/// <summary>Asks the lease for a facility that a plugin offers on its connection.</summary>
	/// <typeparam name="T">The facility, for example <see cref="IFileTransferProvider"/>.</typeparam>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the facility, or <see langword="null"/> when no plugin offers it for this lease; the caller decides what that means.</returns>
	/// <exception cref="ObjectDisposedException">The lease is disposed.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost; the message is fixed text.</exception>
	/// <exception cref="NetTillerException">A provider failed; the message is fixed text and the exception carries the classification of the failure (<see cref="NetTillerException.FailureKind"/>), none of its message.</exception>
	/// <exception cref="DeviceUnsupportedException">The output of the session is redacted (<see cref="NetTillerOptions.RedactCommandOutput"/>): a facility can hand out device text as the device printed it, so no provider is asked.</exception>
	/// <remarks>
	/// <para>
	/// The providers that were registered (see <see cref="IDeviceCapabilityProvider{T}"/>) are asked in registration order and the first that answers with a value serves the lease. The lease resolves a
	/// facility once and returns the same instance afterwards, owns it, and disposes it when the lease ends. There is no synchronous variant: a provider may need the network.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public ValueTask<T?> GetCapabilityAsync<T>(CancellationToken cancellationToken = default)
		where T : class
	{
		ThrowIfUnusable();

		// Core cannot tell which facility reads from the device, so a lease of a session that redacts its output gives none: a command channel of its own would hand out raw text.
		return _session.RedactsOutput
			? throw new DeviceUnsupportedException(CAPABILITIES_REFUSED_MESSAGE)
			: _capabilities.GetAsync<T>(cancellationToken);
	}

	/// <summary>The message of the refusal of a facility on a lease whose session redacts its output.</summary>
	internal const string CAPABILITIES_REFUSED_MESSAGE =
		"The facilities of a leased session are not available while the output is redacted (NetTillerOptions.RedactCommandOutput): a facility can hand out device text as the device printed it.";

	/// <summary>Closes the session, disposes the facilities and releases the slot.</summary>
	/// <returns>A task that completes when the session is closed (or abandoned after <see cref="NetTillerOptions.SessionCloseTimeout"/>), the facilities are disposed and the slot is released. It never throws; a second call returns at once.</returns>
	/// <remarks>
	/// <para>
	/// When an operation of the session is still running, the close refuses new operations at once, waits for the running one for up to half of <see cref="NetTillerOptions.SessionCloseTimeout"/>, cancels it
	/// after that, and gives it a tenth of the timeout to let go of the connection. The cleanup of the driver (restoring a setting of the device, leaving a configuration mode, the logout) runs only after the
	/// operation let go, with what is left of one timeout, so the cleanup never reads or writes beside the operation. When the operation had to be cancelled, a driver that restores nothing has the connection
	/// aborted instead of cleaned up, and so has an operation that never lets go; a warning is logged for the latter. The call returns within <see cref="NetTillerOptions.SessionCloseTimeout"/>, apart from the separately bounded close of the transport itself.
	/// </para>
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		try
		{
			await _lostRegistration.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			try
			{
				await _session.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				try
				{
					await _capabilities.DisposeAsync().ConfigureAwait(false);
				}
				finally
				{
					await _releaseSlot().ConfigureAwait(false);
				}
			}
		}
	}

	private void OnLost()
	{
		if (Interlocked.Exchange(ref _lost, 1) != 0)
		{
			return;
		}

		_session.Abandon();
		_onLost?.Invoke();
	}

	private void ThrowIfUnusable()
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
		if (Volatile.Read(ref _lost) != 0)
		{
			throw new DeviceConnectionException(LOST_MESSAGE);
		}
	}
}
