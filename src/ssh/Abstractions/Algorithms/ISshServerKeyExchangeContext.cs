// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// What a running key exchange method gets from a server connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 8; RFC 4462 section 5.
/// </para>
/// </remarks>
public interface ISshServerKeyExchangeContext : ISshKeyExchangeContext
{
	/// <summary>Gets the public blob of the host key for the negotiated host key algorithm.</summary>
	/// <value>Empty when the connection uses no host key, as with the <c>null</c> algorithm.</value>
	ReadOnlyMemory<byte> HostKeyBlob { get; }

	/// <summary>Signs the exchange hash with the host key and the negotiated host key algorithm.</summary>
	/// <param name="exchangeHash">The hash, which is read before the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the signature blob. The caller owns the memory. The key can be
	/// held in hardware or by another process, so the call can take long.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when the connection uses no host key.</exception>
	/// <exception cref="SshException">Thrown when the signer fails.</exception>
	ValueTask<ReadOnlyMemory<byte>> SignExchangeHashAsync(ReadOnlyMemory<byte> exchangeHash, CancellationToken cancellationToken = default);
}
