// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.BouncyCastle.Doubles;

/// <summary>Hands out the given bytes, so that a private value of a run is known.</summary>
internal sealed class FixedRandom(byte[] bytes) : ISshRandom
{
	public void Fill(Span<byte> destination)
	{
		Assert.True(destination.Length <= bytes.Length, "The run asks for more random bytes than the test gave.");
		bytes.AsSpan(0, destination.Length).CopyTo(destination);
	}
}
