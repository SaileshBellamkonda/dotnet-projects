// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// Opens the connection to a device for one session protocol and returns the character channel the session engine drives.
/// </summary>
/// <remarks>
/// <para>
/// The wire protocols are packages of their own: each package registers a factory named by the key of its protocol (<see cref="TransportDescriptor.Key"/>), and a third party registers its own
/// under a key of its choice. The client resolves the factory by that key, so the core has no wire code, no dependency on a wire library and no protocol key of its own. A request for a transport for which no factory is registered in the credential domain is refused with a
/// <see cref="DeviceUnsupportedException"/> whose fixed text points at the <c>Use...Protocol</c> verbs that select a session protocol.
/// </para>
/// <para>
/// A factory owns everything it opens. When <see cref="CreateAsync"/> fails or is cancelled it has released every socket, client and key it created, and the exception
/// carries no secret and no text the device sent. On success the returned transport owns the connection and releases it in <see cref="IAsyncDisposable.DisposeAsync"/>
/// (bounded by <see cref="DeviceTransportRequest.SessionCloseTimeout"/>); a transport that can be torn down from another thread implements
/// <see cref="IAbortableTransport"/>.
/// </para>
/// </remarks>
public interface IDeviceTransportFactory
{
	/// <summary>Gets the name of the transport this factory opens.</summary>
	/// <value>A non-empty name, compared ignoring case: the <see cref="TransportDescriptor.Key"/> of the protocol that the factory serves.</value>
	string Name { get; }

	/// <summary>Opens a connection to the device described by the request.</summary>
	/// <param name="request">What to connect to and how: endpoint, credentials, timeouts, limits, clock and logger.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the open transport, ready for the first read.</returns>
	/// <remarks>
	/// <para>
	/// Failures are reported with the exception types of the core, with fixed messages: <see cref="DeviceConnectionException"/> (the endpoint cannot be reached),
	/// <see cref="DeviceConnectTimeoutException"/> (<see cref="DeviceTransportRequest.ConnectionTimeout"/> elapsed), <see cref="DeviceAuthenticationException"/> (the credentials
	/// were refused or are missing), <see cref="DeviceHostKeyException"/> (the identity of the device could not be verified) and <see cref="DeviceUnsupportedException"/> (the
	/// transport is not allowed or cannot serve the request). Cancellation by the caller propagates as an <see cref="OperationCanceledException"/>.
	/// </para>
	/// <para>
	/// A request with <see cref="DeviceTransportRequest.OpenShell"/> set to <see langword="false"/> asks for a connection that is authenticated and carries no interactive channel. A factory that cannot
	/// serve it throws a <see cref="DeviceUnsupportedException"/> before it opens anything.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default);
}
