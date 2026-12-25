// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>Verifies <c>ssh-mldsa-44</c>, <c>-65</c> and <c>-87</c>: pure ML-DSA with an empty context.</summary>
/// <remarks>Specification: draft-sfluhrer-ssh-mldsa-08 sections 6 to 8.</remarks>
internal sealed class SshMlDsaAlgorithm(SshMlDsaParameterSet set, ISshPostQuantumPlatform platform) : ISshPublicKeyAlgorithm
{
	// Every verb that adds a parameter set registers this one factory, which makes the two registrations one item.
	public static Func<IServiceProvider, ISshPublicKeyAlgorithm> FactoryOf(SshMlDsaParameterSet set) =>
		provider => new SshMlDsaAlgorithm(set, provider.GetRequiredService<ISshPostQuantumPlatform>());

	public string Name => set.Name;

	public string KeyType => set.Name;

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		// Both lengths are fixed, and nothing of another length is handed to the platform.
		if (!platform.IsMlDsaSupported
			|| !SshPostQuantumEncoding.TryRead(publicKey.Blob.Span, set.Name, out ReadOnlySpan<byte> key)
			|| key.Length != set.Algorithm.PublicKeySizeInBytes
			|| !SshPostQuantumEncoding.TryRead(signature, set.Name, out ReadOnlySpan<byte> value)
			|| value.Length != set.Algorithm.SignatureSizeInBytes)
		{
			return false;
		}

		try
		{
			using MLDsa mlDsa = MLDsa.ImportMLDsaPublicKey(set.Algorithm, key);

			return platform.VerifyMlDsa(mlDsa, data, value, []);
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			return false;
		}
	}
}
