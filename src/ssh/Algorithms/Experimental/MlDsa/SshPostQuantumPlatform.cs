// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The platform as the class library reports it.</summary>
/// <remarks>Specification: draft-sfluhrer-ssh-mldsa-08 section 6.</remarks>
internal sealed class SshPostQuantumPlatform : ISshPostQuantumPlatform
{
	// It holds nothing, so one instance serves every host.
	public static SshPostQuantumPlatform Instance { get; } = new();

	public bool IsMlDsaSupported => MLDsa.IsSupported;

	public bool IsMlKemSupported => MLKem.IsSupported;

	public bool VerifyMlDsa(MLDsa publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> context)
	{
		ArgumentNullException.ThrowIfNull(publicKey);

		return publicKey.VerifyData(data, signature, context);
	}
}
