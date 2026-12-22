// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The connection's side of one authentication request of a client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 5 and 6.
/// </para>
/// </remarks>
public interface ISshServerAuthenticationContext : ISshAuthenticationContext
{
	/// <summary>Gets the fields of the request that follow the method name.</summary>
	/// <value>
	/// Untrusted. It can hold secrets, stays valid until the run completes and is zeroed then.
	/// </value>
	ReadOnlyMemory<byte> RequestFields { get; }

	/// <summary>Gets the address of the client.</summary>
	/// <value><see langword="null"/> when the carrier has none.</value>
	EndPoint? RemoteEndPoint { get; }

	/// <summary>Waits for the client's next message of the method.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns a declared message of the client. Its body stays valid until the
	/// run completes.
	/// </returns>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection has ended, also because the client sent a message the method did not declare.
	/// </exception>
	ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default);
}
