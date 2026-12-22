// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>An RSA private key, as a host key or a user key.</summary>
/// <remarks>Specification: RFC 4253 section 6.6; RFC 8332 section 3.</remarks>
public sealed class SshRsaPrivateKey : ISshPrivateKey
{
	/// <summary>Initializes a new instance of the <see cref="SshRsaPrivateKey"/> class.</summary>
	/// <param name="key">The key, which this instance disposes.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is <see langword="null"/>.</exception>
	public SshRsaPrivateKey(RSA key) => throw new NotImplementedException();

	/// <inheritdoc />
	public SshPublicKey PublicKey => throw new NotImplementedException();

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	public Memory<byte> ExportPkcs8PrivateKey() => throw new NotImplementedException();

	/// <inheritdoc />
	public Memory<byte> ExportAgentPrivateKey() => throw new NotImplementedException();

	/// <inheritdoc />
	public void Dispose() => throw new NotImplementedException();
}
