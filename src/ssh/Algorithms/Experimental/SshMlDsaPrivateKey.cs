// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// An ML-DSA private key: <c>ssh-mldsa-44</c>, <c>-65</c> or <c>-87</c>.
/// </summary>
/// <remarks>
/// <para>
/// It signs pure ML-DSA with an empty context. Its PKCS#8 form keeps the 32 byte seed when the key has one.
/// </para>
/// <para>
/// Specification: draft-sfluhrer-ssh-mldsa-08 sections 5 and 6.
/// </para>
/// </remarks>
public sealed class SshMlDsaPrivateKey : ISshPrivateKey
{
	/// <summary>Creates the key.</summary>
	/// <param name="key">The key, which this instance then owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public SshMlDsaPrivateKey(MLDsa key) => throw new NotImplementedException();

	/// <inheritdoc/>
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <inheritdoc/>
	public IReadOnlyList<string> Algorithms => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public Memory<byte> ExportPkcs8PrivateKey() => throw new NotImplementedException();

	/// <inheritdoc/>
	public Memory<byte> ExportAgentPrivateKey() => throw new NotImplementedException();

	/// <inheritdoc/>
	public void Dispose() => throw new NotImplementedException();
}
