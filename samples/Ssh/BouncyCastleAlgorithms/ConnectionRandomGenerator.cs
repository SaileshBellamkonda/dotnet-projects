// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Org.BouncyCastle.Crypto.Prng;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// Lets BouncyCastle take its random bytes from the source of the connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class ConnectionRandomGenerator(ISshRandom random) : IRandomGenerator
{
	// The source of the connection is strong on its own and takes no seed.
	public void AddSeedMaterial(byte[] seed)
	{
	}

	public void AddSeedMaterial(ReadOnlySpan<byte> inSeed)
	{
	}

	public void AddSeedMaterial(long seed)
	{
	}

	public void NextBytes(byte[] bytes) => random.Fill(bytes);

	public void NextBytes(byte[] bytes, int start, int len) => random.Fill(bytes.AsSpan(start, len));

	public void NextBytes(Span<byte> bytes) => random.Fill(bytes);
}
