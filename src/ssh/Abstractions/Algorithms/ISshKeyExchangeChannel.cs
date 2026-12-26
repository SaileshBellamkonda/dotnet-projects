// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>Carries the messages of a key exchange between an authority and the connection that reads the peer.</summary>
/// <remarks>
/// <para>
/// A payload starts with its message number. The authority checks which messages the method declares.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
public interface ISshKeyExchangeChannel
{
	/// <summary>Sends one message of the exchange.</summary>
	/// <param name="payload">The message, number first. It is read before the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	ValueTask SendAsync(ReadOnlyMemory<byte> payload, CancellationToken cancellationToken = default);

	/// <summary>Waits for the peer's next message of the exchange.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the message, number first.</returns>
	ValueTask<ReadOnlyMemory<byte>> ReceiveAsync(CancellationToken cancellationToken = default);
}
