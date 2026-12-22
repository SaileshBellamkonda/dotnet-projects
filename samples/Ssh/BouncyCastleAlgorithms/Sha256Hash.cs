// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto.Digests;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// SHA-256.
/// </summary>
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
}
