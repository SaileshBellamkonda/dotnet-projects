// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>One of the three NIST curves with what SSH ties to it.</summary>
/// <remarks>Specification: RFC 5656 sections 6.2.1, 10.1 and 10.3.</remarks>
internal sealed class SshNistCurve
{
	private readonly string _friendlyName;

	private SshNistCurve(string identifier, ECCurve curve, string oid, string friendlyName, HashAlgorithmName hash, int fieldLength)
	{
		Identifier = identifier;
		AlgorithmName = "ecdsa-sha2-" + identifier;
		Curve = curve;
		Oid = oid;
		_friendlyName = friendlyName;
		Hash = hash;
		FieldLength = fieldLength;
	}

	public static SshNistCurve P256 { get; } = new("nistp256", ECCurve.NamedCurves.nistP256, "1.2.840.10045.3.1.7", "nistP256", HashAlgorithmName.SHA256, 32);

	public static SshNistCurve P384 { get; } = new("nistp384", ECCurve.NamedCurves.nistP384, "1.3.132.0.34", "nistP384", HashAlgorithmName.SHA384, 48);

	public static SshNistCurve P521 { get; } = new("nistp521", ECCurve.NamedCurves.nistP521, "1.3.132.0.35", "nistP521", HashAlgorithmName.SHA512, 66);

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
