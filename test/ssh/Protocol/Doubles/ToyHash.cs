// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>SHA-256 or SHA-384 from the .NET class library, as the hash of a toy method.</summary>
internal sealed class ToyHash(HashAlgorithmName algorithm) : ISshHash
{
	public static ToyHash Sha256 => new(HashAlgorithmName.SHA256);

	public static ToyHash Sha384 => new(HashAlgorithmName.SHA384);

	public static ToyHash Sha1 => new(HashAlgorithmName.SHA1);

	public int HashLength => CryptographicOperations.HashData(algorithm, []).Length;

	public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination) => CryptographicOperations.HashData(algorithm, data, destination);

	public ISshIncrementalHash CreateIncremental() => new Incremental(algorithm);

	private sealed class Incremental(HashAlgorithmName algorithm) : ISshIncrementalHash
	{
		private readonly IncrementalHash _hash = IncrementalHash.CreateHash(algorithm);

		public void Append(ReadOnlySpan<byte> data) => _hash.AppendData(data);

		public void GetHashAndReset(Span<byte> destination) => _hash.GetHashAndReset(destination);

		public void Dispose() => _hash.Dispose();
	}
}
