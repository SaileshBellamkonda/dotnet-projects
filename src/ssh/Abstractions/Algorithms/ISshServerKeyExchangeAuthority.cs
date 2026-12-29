// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// The part of a server's key exchange that holds the host keys: it builds the KEXINIT, runs the server side of the
/// negotiated method and keeps the session identifier.
/// </summary>
/// <remarks>
/// <para>
/// One instance serves one connection and is called for one exchange at a time. It offers no way to sign bytes a caller
/// chooses: a host key signs only the hash of an exchange the instance computed.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7.1, 7.2 and 8.
/// </para>
/// </remarks>
public interface ISshServerKeyExchangeAuthority
{
	/// <summary>Gets the session identifier: the exchange hash of the first exchange.</summary>
	/// <value>Empty before the first exchange has completed.</value>
	ReadOnlyMemory<byte> SessionId { get; }

	/// <summary>Builds the payload of the server's KEXINIT for the next exchange, with a new random cookie.</summary>
	/// <remarks>
	/// It returns at once, since it is called while the connection starts an exchange. An implementation in another
	/// process has the next one ready.
	/// </remarks>
	/// <returns>The payload.</returns>
	ReadOnlyMemory<byte> CreateKexInit();

	/// <summary>
	/// Negotiates from both KEXINIT messages and runs the server side of the method against the last one that
	/// <see cref="CreateKexInit"/> built.
	/// </summary>
	/// <param name="request">The identification lines and the client's KEXINIT.</param>
	/// <param name="channel">What sends and receives the messages of the method.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the secret and the hash for the keys of the connection.</returns>
	/// <exception cref="InvalidOperationException">Thrown when no unused KEXINIT of this instance waits for the exchange.</exception>
	/// <exception cref="SshException">Thrown when nothing matches or the method fails.</exception>
	ValueTask<SshKeyExchangeResult> RunAsync(
		SshServerKeyExchangeRequest request,
		ISshKeyExchangeChannel channel,
		CancellationToken cancellationToken = default);
}
