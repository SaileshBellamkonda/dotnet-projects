// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The SHA-2 hashes the key exchange methods use.</summary>
/// <remarks>Specification: RFC 5656 section 6.2.1; RFC 10042 section 2.3.</remarks>
public sealed class SshSha2Hash : ISshHash
{
	private readonly HashAlgorithmName _name;

	private SshSha2Hash(HashAlgorithmName name, int hashLength)
	{
		_name = name;
		HashLength = hashLength;
	}

	/// <summary>Gets SHA-256.</summary>
	/// <value>The hash of <c>nistp256</c> methods and of <c>rsa2048-sha256</c>.</value>
	public static SshSha2Hash Sha256 { get; } = new(HashAlgorithmName.SHA256, SHA256.HashSizeInBytes);

	/// <summary>Gets SHA-384.</summary>
	/// <value>The hash of <c>nistp384</c> methods.</value>
	public static SshSha2Hash Sha384 { get; } = new(HashAlgorithmName.SHA384, SHA384.HashSizeInBytes);

	/// <summary>Gets SHA-512.</summary>
	/// <value>The hash of <c>nistp521</c> methods.</value>
	public static SshSha2Hash Sha512 { get; } = new(HashAlgorithmName.SHA512, SHA512.HashSizeInBytes);

	/// <inheritdoc />
	public int HashLength { get; }

	/// <inheritdoc />
	public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination) => CryptographicOperations.HashData(_name, data, destination);

	/// <inheritdoc />
	public ISshIncrementalHash CreateIncremental() => new Incremental(_name);

	private sealed class Incremental(HashAlgorithmName name) : ISshIncrementalHash
	{
		private readonly IncrementalHash _hash = IncrementalHash.CreateHash(name);

		public void Append(ReadOnlySpan<byte> data) => _hash.AppendData(data);

		public void GetHashAndReset(Span<byte> destination) => _hash.GetHashAndReset(destination);

		public void Dispose() => _hash.Dispose();
	}
}
