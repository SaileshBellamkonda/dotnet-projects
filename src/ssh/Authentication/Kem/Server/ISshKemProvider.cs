// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Kem.Server;

/// <summary>
/// Encapsulates for the server.
/// </summary>
/// <remarks>
/// <para>
/// The package brings one over the class library's ML-KEM; a host registers its own as a service to use another one, keyed
/// by the name of a named server to use it for that server only. The key was checked for its form and authorized before
/// it is given here. A provider that returns without writing the secret lets nobody in.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1 and 5.
/// </para>
/// </remarks>
public interface ISshKemProvider
{
	/// <summary>Gets whether the platform can encapsulate.</summary>
	/// <value>When <see langword="false"/>, the method is not offered and the start says so in the log.</value>
	bool IsSupported { get; }

	/// <summary>Makes a shared secret for a public key.</summary>
	/// <param name="algorithm">One of the algorithm names of <see cref="SshKemAlgorithmNames"/>.</param>
	/// <param name="encapsulationKey">The key bytes of the blob.</param>
	/// <param name="ciphertext">Receives the ciphertext, of the length of the algorithm.</param>
	/// <param name="sharedSecret">Receives the 32 byte secret. The caller erases it after use.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when both are written.</returns>
	ValueTask EncapsulateAsync(
		string algorithm,
		ReadOnlyMemory<byte> encapsulationKey,
		Memory<byte> ciphertext,
		Memory<byte> sharedSecret,
		CancellationToken cancellationToken = default);
}
