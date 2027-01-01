// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A host key for the in-process server, with the SHA-256 fingerprint a client pins.
/// </summary>
/// <remarks>Each instance is a fresh ECDSA key, so two instances stand for the old and the new key of a device whose key is rotated.</remarks>
internal sealed class HostKeyMaterial
{
	private readonly ECParameters _parameters;

	private HostKeyMaterial(ECParameters parameters, string fingerprint)
	{
		_parameters = parameters;
		FingerprintSha256 = fingerprint;
	}

	/// <summary>Gets the algorithm name the server presents.</summary>
	/// <value>The SSH name of the key type.</value>
	internal static string Algorithm => "ecdsa-sha2-nistp256";

	/// <summary>Gets the fingerprint in the form a pin uses.</summary>
	/// <value>Unpadded base64 of the SHA-256 of the public key blob.</value>
	internal string FingerprintSha256 { get; }

	/// <summary>Generates a new host key.</summary>
	/// <returns>The key.</returns>
	internal static HostKeyMaterial Create()
	{
		using ECDsa generated = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECParameters parameters = generated.ExportParameters(includePrivateParameters: true);
		using SshEcdsaPrivateKey key = InProcessSshHost.CreateHostKey(parameters);
		return new HostKeyMaterial(parameters, InProcessSshHost.Fingerprint(key));
	}

	/// <summary>Makes the private key for one server, which owns and disposes it.</summary>
	/// <returns>The key.</returns>
	internal SshEcdsaPrivateKey CreatePrivateKey() => InProcessSshHost.CreateHostKey(_parameters);
}
