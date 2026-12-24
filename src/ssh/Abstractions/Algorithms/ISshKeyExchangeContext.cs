// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// What a running key exchange method gets from its connection, on either side.
/// </summary>
/// <remarks>
/// <para>
/// A context serves one run of one method. The method makes one call at a time.
/// </para>
/// <para>
/// <see cref="SendAsync"/> does not wait until a message is written: the message joins a queue of the connection. The
/// connection ends with a protocol error when more than 1024 writes wait in that queue, as if the peer did not take
/// what it is sent. A method that sends many messages therefore receives from the peer in between, and never sends
/// anything near 1024 messages in a row.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.
/// </para>
/// </remarks>
public interface ISshKeyExchangeContext
{
	/// <summary>Gets the host key algorithm the two sides negotiated.</summary>
	/// <value>The negotiated name.</value>
	string HostKeyAlgorithm { get; }

	/// <summary>Gets the random source of the connection.</summary>
	/// <value>
	/// A method takes its private values and other random bytes from it, so that the host's choice of source reaches it.
	/// </value>
	ISshRandom Random { get; }

	/// <summary>Sends a message of the method.</summary>
	/// <param name="message">
	/// A declared message of this side. Its body is read before the returned task completes, after which the caller
	/// can reuse or zero the buffer.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	/// <exception cref="ArgumentException">Thrown when the method did not declare the message for this side.</exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default);

	/// <summary>Waits for the peer's next message of the method.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns a declared message of the peer. Its body stays valid until the
	/// run of the method completes.
	/// </returns>
	/// <exception cref="SshDisconnectedException">
	/// Thrown when the connection has ended, also because the peer sent a message the method did not declare or sent
	/// one too often.
	/// </exception>
	ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default);

	/// <summary>Computes the exchange hash.</summary>
	/// <param name="methodFields">
	/// The encoded fields of the method, in the order its specification gives them. They go between the two key
	/// exchange init payloads and the shared secret. The identification strings and the init payloads are added by the
	/// connection.
	/// </param>
	/// <param name="sharedSecret">
	/// The raw shared secret, before encoding. It is encoded as the method declares, and no copy of it outlives the
	/// call.
	/// </param>
	/// <param name="destination">
	/// Receives the exchange hash; it is exactly as long as a digest of <see cref="ISshKeyExchangeAlgorithm.Hash"/>.
	/// </param>
	/// <remarks>
	/// Specification: RFC 4253 section 8; RFC 5656 section 4; RFC 10042 section 2.5.
	/// </remarks>
	void ComputeExchangeHash(ReadOnlySpan<byte> methodFields, ReadOnlySpan<byte> sharedSecret, Span<byte> destination);
}
