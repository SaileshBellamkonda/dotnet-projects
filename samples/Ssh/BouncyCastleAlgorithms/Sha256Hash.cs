// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto.Digests;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// SHA-256.
/// </summary>
/// <remarks>
/// <para>
/// Specification: FIPS 180-4 section 6.2, <see href="https://doi.org/10.6028/NIST.FIPS.180-4"/>.
/// </para>
/// </remarks>
internal sealed class Sha256Hash : ISshHash
{
	/// <inheritdoc/>
	public int HashLength => 32;

	/// <inheritdoc/>
	public void ComputeHash(ReadOnlySpan<byte> data, Span<byte> destination)
	{
		Sha256Digest digest = new();
		digest.BlockUpdate(data);
		digest.DoFinal(destination);
	}

	/// <inheritdoc/>
	public ISshIncrementalHash CreateIncremental() => new Incremental();

	private sealed class Incremental : ISshIncrementalHash
	{
		private readonly Sha256Digest _digest = new();

		public void Append(ReadOnlySpan<byte> data) => _digest.BlockUpdate(data);

		// DoFinal resets the digest.
		public void GetHashAndReset(Span<byte> destination) => _digest.DoFinal(destination);

		public void Dispose() => _digest.Reset();
	}
}
