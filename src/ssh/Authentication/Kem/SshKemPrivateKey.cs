// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Security.Cryptography;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// An ML-KEM decapsulation key in memory.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 section 5.
/// </para>
/// </remarks>
public sealed class SshKemPrivateKey : ISshKemPrivateKey
{
	/// <summary>Creates the key.</summary>
	/// <param name="key">The ML-KEM key, which this instance then owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public SshKemPrivateKey(MLKem key) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <inheritdoc/>
	public string Algorithm => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DecapsulateAsync(ReadOnlyMemory<byte> ciphertext, Memory<byte> sharedSecret, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public void Dispose() => throw new NotImplementedException();
}
