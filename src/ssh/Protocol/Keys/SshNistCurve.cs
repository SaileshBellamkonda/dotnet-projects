// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>One of the three NIST curves with what SSH ties to it.</summary>
/// <remarks>
/// Specification: RFC 5656 sections 4, 6.2.1, 10.1 and 10.3; NIST SP 800-186 section 3.2.1 for the curve equations.
/// </remarks>
internal sealed class SshNistCurve
{
	private readonly string _friendlyName;

	// The curve is y^2 = x^3 - 3x + b modulo the prime.
	private readonly BigInteger _prime;
	private readonly BigInteger _b;

	private SshNistCurve(
		string identifier,
		ECCurve curve,
		string oid,
		string friendlyName,
		HashAlgorithmName hash,
		int fieldLength,
		BigInteger prime,
		string b)
	{
		_prime = prime;
		_b = BigInteger.Parse("0" + b, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		Identifier = identifier;
		AlgorithmName = "ecdsa-sha2-" + identifier;
		Curve = curve;
		Oid = oid;
		_friendlyName = friendlyName;
		Hash = hash;
		FieldLength = fieldLength;
	}

	public static SshNistCurve P256 { get; } = new(
		"nistp256",
		ECCurve.NamedCurves.nistP256,
		"1.2.840.10045.3.1.7",
		"nistP256",
		HashAlgorithmName.SHA256,
		32,
		(BigInteger.One << 256) - (BigInteger.One << 224) + (BigInteger.One << 192) + (BigInteger.One << 96) - 1,
		"5ac635d8aa3a93e7b3ebbd55769886bc651d06b0cc53b0f63bce3c3e27d2604b");

	public static SshNistCurve P384 { get; } = new(
		"nistp384",
		ECCurve.NamedCurves.nistP384,
		"1.3.132.0.34",
		"nistP384",
		HashAlgorithmName.SHA384,
		48,
		(BigInteger.One << 384) - (BigInteger.One << 128) - (BigInteger.One << 96) + (BigInteger.One << 32) - 1,
		"b3312fa7e23ee7e4988e056be3f82d19181d9c6efe8141120314088f5013875ac656398d8a2ed19d2a85c8edd3ec2aef");

	public static SshNistCurve P521 { get; } = new(
		"nistp521",
		ECCurve.NamedCurves.nistP521,
		"1.3.132.0.35",
		"nistP521",
		HashAlgorithmName.SHA512,
		66,
		(BigInteger.One << 521) - 1,
		"51953eb9618e1c9a1f929a21a0b68540eea2da725b99b315f3b8b489918ef109e156193951ec7e937b1652c0bd3bb1bf073573df883d2c34f1ef451fd46b503f00");

	/// <summary>Gets the curve identifier that key blobs hold.</summary>
	public string Identifier { get; }

	/// <summary>Gets the name of the key type and of its signature algorithm.</summary>
	public string AlgorithmName { get; }

	public ECCurve Curve { get; }

	/// <summary>Gets the object identifier of the curve (RFC 5656 section 10.1).</summary>
	public string Oid { get; }

	public HashAlgorithmName Hash { get; }

	/// <summary>Gets the length of a coordinate and of the order, in bytes.</summary>
	public int FieldLength { get; }

	/// <summary>
	/// Tells whether two coordinates, each big-endian, name a point of the curve: both below the prime and on the curve.
	/// The point at infinity has no coordinates, and (0, 0) is not on any of the three.
	/// </summary>
	public bool Holds(ReadOnlySpan<byte> x, ReadOnlySpan<byte> y)
	{
		BigInteger px = new(x, isUnsigned: true, isBigEndian: true);
		BigInteger py = new(y, isUnsigned: true, isBigEndian: true);

		return px < _prime && py < _prime && ((py * py) - (px * px * px) + (3 * px) - _b) % _prime == 0;
	}

	/// <summary>Finds the curve of a key, or <see langword="null"/> for any other curve.</summary>
	public static SshNistCurve? Find(ECCurve curve)
	{
		if (!curve.IsNamed)
		{
			return null;
		}

		// Windows may give a named curve by its name alone, so the object identifier is not the only mark.
		foreach (SshNistCurve known in (SshNistCurve[])[P256, P384, P521])
		{
			if (curve.Oid.Value == known.Oid || string.Equals(curve.Oid.FriendlyName, known._friendlyName, StringComparison.OrdinalIgnoreCase))
			{
				return known;
			}
		}

		return null;
	}
}
