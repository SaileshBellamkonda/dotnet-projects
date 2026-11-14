// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using FxSsh;
using FxSsh.Algorithms;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A host key for the in-process server, with the SHA-256 fingerprint a client pins.
/// </summary>
/// <remarks>Each instance is a fresh ECDSA key, so two instances stand for the old and the new key of a device whose key is rotated.</remarks>
internal sealed class HostKeyMaterial
{
	private const string CURVE = "nistp256";

	private HostKeyMaterial(string pem, string fingerprint)
	{
		Pem = pem;
		FingerprintSha256 = fingerprint;
	}

	/// <summary>Gets the private key as PEM.</summary>
	/// <value>PKCS#8 PEM text.</value>
	internal string Pem { get; }

	/// <summary>Gets the algorithm name the server presents.</summary>
	/// <value>The SSH name of the key type.</value>
	internal static string Algorithm => "ecdsa-sha2-" + CURVE;

	/// <summary>Gets the fingerprint in the form a pin uses.</summary>
	/// <value>Unpadded base64 of the SHA-256 of the public key blob.</value>
	internal string FingerprintSha256 { get; }

	/// <summary>Generates a new host key.</summary>
	/// <returns>The key.</returns>
	internal static HostKeyMaterial Create()
	{
		string pem = KeyGenerator.GenerateECDsaKeyPem(CURVE);
		EcdsaKey key = new(CURVE, pem);
		return new HostKeyMaterial(pem, Convert.ToBase64String(SHA256.HashData(key.CreateKeyAndCertificatesData())).TrimEnd('='));
	}
}
