// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A random source a host puts in place of the default; it is not random.</summary>
internal sealed class FakeRandom : ISshRandom
{
	public void Fill(Span<byte> destination) => destination.Clear();
}
