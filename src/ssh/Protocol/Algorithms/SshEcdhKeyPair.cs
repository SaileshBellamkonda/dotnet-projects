// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;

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
	private const byte UNCOMPRESSED = 4;

	private readonly SshNistCurve _curve;
	private readonly ECDiffieHellman _key;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshEcdhKeyPair"/> class with a new key.</summary>
	/// <param name="curve">The curve: nistP256, nistP384 or nistP521.</param>
	/// <exception cref="ArgumentException">Thrown when the curve is another one.</exception>
	public SshEcdhKeyPair(ECCurve curve)
	{
		_curve = SshNistCurve.Find(curve) ?? throw new ArgumentException("The curve is not nistP256, nistP384 or nistP521.", nameof(curve));
		_key = ECDiffieHellman.Create(_curve.Curve);
		ECPoint point = _key.ExportParameters(includePrivateParameters: false).Q;
		PublicPoint = (byte[])[UNCOMPRESSED, .. point.X!, .. point.Y!];
	}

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
	/// <exception cref="ObjectDisposedException">Thrown when the key pair is disposed.</exception>
	public byte[] ComputeSharedSecret(ReadOnlySpan<byte> peerPoint)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		int length = _curve.FieldLength;

		// Checked here and not left to the platform, so that every platform refuses the same points.
		// Gaps ALG-G3, ALG-G7.
		if (peerPoint.Length != 1 + (2 * length) || peerPoint[0] != UNCOMPRESSED
			|| !_curve.Holds(peerPoint.Slice(1, length), peerPoint[(1 + length)..]))
		{
			throw Refused(null);
		}

		ECParameters parameters = new()
		{
			Curve = _curve.Curve,
			Q = new ECPoint { X = peerPoint.Slice(1, length).ToArray(), Y = peerPoint[(1 + length)..].ToArray() },
		};

		try
		{
			using ECDiffieHellman peer = ECDiffieHellman.Create(parameters);
			using ECDiffieHellmanPublicKey publicKey = peer.PublicKey;

			return _key.DeriveRawSecretAgreement(publicKey);
		}
		catch (CryptographicException exception)
		{
			throw Refused(exception);
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		_disposed = true;
		_key.Dispose();
	}

	private static SshException Refused(Exception? inner) =>
		new("The public point of the peer is not a valid uncompressed point of the curve.", inner)
		{
			DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
		};
}
