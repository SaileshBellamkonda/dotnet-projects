// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Opens a session that the caller holds, for work that does not fit one call: several steps with decisions in between, a session shared with a protocol client, a lease that outlives one method.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="INetTillerClient"/> connects, runs and disconnects in one call. This interface is the other half: <see cref="OpenAsync"/> does the first part of such a call and hands the result to the caller as a
/// <see cref="DeviceSessionLease"/>. The client registered by <c>AddNetTiller</c> implements both interfaces and both resolve to the same instance (and, with a service key, to the same keyed instance), so a lease and a
/// one-shot call to one device count against the same limit of sessions.
/// </para>
/// <para>
/// <b>Pipeline.</b> An open goes through the same steps as every other call: the target is resolved against the credential domain and checked before anything is opened, the credentials are looked up, the operation
/// filters run, a slot of the device is taken from the <see cref="IDeviceLeaseCoordinator"/> (waiting up to <see cref="NetTillerOptions.SessionAcquireTimeout"/>), the session is opened with the connect retry of the
/// domain, and the privileged mode is entered when it is asked for. It is recorded as a connect operation of the telemetry. The session is not closed when the call returns, and it never takes part in the session pool
/// of the client: when the slot is refused because idle pooled connections of the device hold it, the client closes them and asks again, and the leased session is closed, not pooled, when the lease ends.
/// </para>
/// <para>
/// <b>Ownership.</b> The caller owns the lease it gets and disposes it. Disposing the client, or the container that holds it, closes the sessions the pool keeps; it does not end the leases callers hold, so a host
/// stops its callers before it stops the container.
/// </para>
/// <para>
/// <b>Governance.</b> A filter (<see cref="INetTillerOperationFilter"/>) sees one operation, <see cref="DeviceOperationKind.Open"/>, around the open. The commands that the caller sends on the session afterwards are not
/// filtered again, as the commands of <see cref="INetTillerClient.ExecuteAsync{T}"/> are not. A rule that must judge every command therefore belongs where every command passes, not in a filter.
/// </para>
/// </remarks>
public interface INetTillerDeviceClient
{
	/// <summary>Opens a session to a device and returns it with the right to use the device.</summary>
	/// <param name="target">The device.</param>
	/// <param name="options">Options that only an open has, or <see langword="null"/> for the defaults.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete. It ends the open; it is not kept by the lease.</param>
	/// <returns>A task that returns the lease. The caller disposes it on every path.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The device type is not configured or is not supported; nothing is opened. Like the other refusals of a target that can never succeed, this one is thrown by the call itself, before a task is returned.</exception>
	/// <exception cref="DeviceConnectionException">The host is not configured or the port is out of range (thrown by the call itself, nothing is opened), or the connection could not be made (reported through the task; nothing is kept).</exception>
	/// <exception cref="DeviceBusyException">No slot of the device became free within <see cref="NetTillerOptions.SessionAcquireTimeout"/>; none is held.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled; no slot and no connection is kept.</exception>
	/// <remarks>
	/// <para>
	/// A failure at any step releases everything the open took (the connection, then the slot) before it reaches the caller, and so does a filter that fails after the open succeeded or asks for it to be repeated: only the
	/// lease that is returned stays open. The failures are those of the one-shot calls (<see cref="DeviceConnectionException"/>, <see cref="DeviceAuthenticationException"/>, <see cref="DeviceHostKeyException"/>,
	/// <see cref="DeviceModeException"/> when the privileged mode is refused, and the others).
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	Task<DeviceSessionLease> OpenAsync(DeviceTarget target, DeviceOpenOptions? options = null, CancellationToken cancellationToken = default);
}
