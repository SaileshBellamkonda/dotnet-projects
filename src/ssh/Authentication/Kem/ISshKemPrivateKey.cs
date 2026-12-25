// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// A decapsulation key a client authenticates with, which may be held anywhere.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.2 and 5.
/// </para>
/// </remarks>
public interface ISshKemPrivateKey : IDisposable
{
	/// <summary>Gets the public key.</summary>
	/// <value>A key of an <c>ssh-mlkem</c> format.</value>
	SshPublicKey PublicKey { get; }

	/// <summary>Gets the algorithm of the key.</summary>
	/// <value>One of <see cref="SshKemAlgorithmNames"/>.</value>
	string Algorithm { get; }

	/// <summary>Recovers the shared secret.</summary>
	/// <param name="ciphertext">The ciphertext, of the length of the algorithm.</param>
	/// <param name="sharedSecret">Receives the 32 byte secret. The caller erases it after use.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the secret is written.</returns>
	ValueTask DecapsulateAsync(ReadOnlyMemory<byte> ciphertext, Memory<byte> sharedSecret, CancellationToken cancellationToken = default);
}
