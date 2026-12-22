// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// What the platform offers of the post-quantum algorithms.
/// </summary>
/// <remarks>
/// <para>
/// The libraries bring one that asks the class library. A host registers its own to turn an algorithm off or to watch the
/// verification. An algorithm the platform does not support is not offered, and the start says so in the log.
/// </para>
/// <para>
/// Specification: draft-sfluhrer-ssh-mldsa-08 section 8; draft-harrison-sshm-mlkem-04 section 3.1.
/// </para>
/// </remarks>
public interface ISshPostQuantumPlatform
{
	/// <summary>Gets whether ML-DSA can be used.</summary>
	/// <value><see langword="true"/> when it can.</value>
	bool IsMlDsaSupported { get; }

	/// <summary>Gets whether ML-KEM can be used.</summary>
	/// <value><see langword="true"/> when it can.</value>
	bool IsMlKemSupported { get; }

	/// <summary>Verifies an ML-DSA signature. It is called only with a signature of the right length.</summary>
	/// <param name="publicKey">The key.</param>
	/// <param name="data">What was signed.</param>
	/// <param name="signature">The signature.</param>
	/// <param name="context">The context string: empty for a plain key.</param>
	/// <returns><see langword="true"/> when the signature is right.</returns>
	bool VerifyMlDsa(MLDsa publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature, ReadOnlySpan<byte> context);
}
