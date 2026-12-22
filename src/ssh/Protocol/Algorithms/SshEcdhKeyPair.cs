// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so Dispose throws.

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>An ephemeral ECDH key pair on a NIST curve, for one key exchange.</summary>
/// <remarks>
/// <para>
/// Public points are in the uncompressed form, which is the only one read. A plug-in method can use this class for the
/// elliptic curve part of its exchange. Instances are not safe for use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 5656 sections 4 and 6.1.
/// </para>
/// </remarks>
public sealed class SshEcdhKeyPair : IDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshEcdhKeyPair"/> class with a new key.</summary>
	/// <param name="curve">The curve: nistP256, nistP384 or nistP521.</param>
	/// <exception cref="ArgumentException">Thrown when the curve is another one.</exception>
	public SshEcdhKeyPair(ECCurve curve) => throw new NotImplementedException();

	/// <summary>Gets the public point.</summary>
	/// <value>The byte <c>04</c>, then x and y, each at the length of the curve.</value>
	public ReadOnlyMemory<byte> PublicPoint { get; }

	/// <summary>Computes the shared secret with the public point of the peer.</summary>
	/// <param name="peerPoint">The point of the peer.</param>
	/// <returns>The x coordinate of the shared point, at the length of the curve. The caller erases it.</returns>
	/// <exception cref="SshException">
	/// Thrown with <see cref="SshDisconnectReason.KeyExchangeFailed"/> when the point has another form or length, or is
	/// not on the curve.
	/// </exception>
	public byte[] ComputeSharedSecret(ReadOnlySpan<byte> peerPoint) => throw new NotImplementedException();

	/// <inheritdoc />
	public void Dispose() => throw new NotImplementedException();
}
