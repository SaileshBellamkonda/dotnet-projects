// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// SHA-1, for the weak key exchange methods only.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 8; FIPS 180-4 section 6.1, <see href="https://doi.org/10.6028/NIST.FIPS.180-4"/>.
/// </para>
/// </remarks>
internal sealed class SshSha1Hash : ISshHash
{
	/// <summary>Gets the one instance.</summary>
	/// <value>The hash, which holds no state.</value>
	public static SshSha1Hash Instance { get; } = new();

	/// <inheritdoc/>
	public int HashLength => SHA1.HashSizeInBytes;

	/// <inheritdoc/>
#pragma warning disable CA5350 // The names of the methods require SHA-1; they are registered only by an explicit verb.
	public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination) => SHA1.HashData(data, destination);
#pragma warning restore CA5350

	/// <inheritdoc/>
	public ISshIncrementalHash CreateIncremental() => new Incremental();

	private sealed class Incremental : ISshIncrementalHash
	{
		private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);

		public void Append(ReadOnlySpan<byte> data) => _hash.AppendData(data);

		public void GetHashAndReset(Span<byte> destination) => _hash.GetHashAndReset(destination);

		public void Dispose() => _hash.Dispose();
	}
}
