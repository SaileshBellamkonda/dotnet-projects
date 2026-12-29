// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// A hash function that a key exchange method uses for the exchange hash and for key derivation.
/// </summary>
/// <remarks>
/// <para>
/// The contract carries bytes only, so a method can use a hash that .NET does not have. An implementation is safe to
/// call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.2.
/// </para>
/// </remarks>
public interface ISshHash
{
	/// <summary>Gets the length of a digest.</summary>
	/// <value>The number of bytes.</value>
	int HashLength { get; }

	/// <summary>Computes the digest of a buffer.</summary>
	/// <param name="data">The data, which can hold secrets and is not kept or copied beyond the call.</param>
	/// <param name="destination">Receives the digest; it is exactly <see cref="HashLength"/> bytes long.</param>
	void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination);

	/// <summary>Starts a digest that takes its data in pieces.</summary>
	/// <returns>A new computation, which the caller owns and disposes.</returns>
	/// <remarks>
	/// <para>
	/// The key derivation and the exchange hash put the shared secret next to other data. Taking the pieces one by one
	/// spares the caller a joined copy of the secret.
	/// </para>
	/// </remarks>
	ISshIncrementalHash CreateIncremental();
}
