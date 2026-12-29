// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Serves a carrier that was opened by other means than the server's listener, such as a connection the server made
/// itself to call home.
/// </summary>
/// <remarks>
/// <para>
/// A server registered in a container has it, under the same name. All members are safe to call from several threads at
/// once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4; RFC 8071 section 1.4.
/// </para>
/// </remarks>
public interface ISshCarrierServer
{
	/// <summary>Serves the carrier and returns its connection once the client has authenticated.</summary>
	/// <remarks>
	/// <para>
	/// The carrier is treated as one the listener accepted: the carrier layers, the address lists, the limits on
	/// unauthenticated connections and the authentication timeout apply to it, it is listed by
	/// <see cref="ISshServerConnections"/>, and a stop of the server ends it.
	/// </para>
	/// <para>
	/// The server keeps serving the connection after the call returns. Disconnecting or disposing the connection ends
	/// it.
	/// </para>
	/// <para>
	/// A separated server takes a socket carrier (<see cref="ISshSocketCarrier"/>) only, such as one of a connection the
	/// server opened itself. The connection runs in another process, so the one returned cannot open channels or ask for
	/// a key exchange; it can send global requests, be disconnected and be waited for.
	/// </para>
	/// </remarks>
	/// <param name="carrier">The connected carrier; the server takes it over, also when the call fails.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete. Cancelling it ends the
	/// connection; after the call has returned it has no effect.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the authenticated connection, in the server's role.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the server is not running.</exception>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the server refuses the carrier or the connection ends before the client has authenticated.
	/// </exception>
	/// <exception cref="SshException">Thrown for any other failure of the connection.</exception>
	ValueTask<ISshConnection> ServeAsync(ISshCarrier carrier, CancellationToken cancellationToken = default);
}
