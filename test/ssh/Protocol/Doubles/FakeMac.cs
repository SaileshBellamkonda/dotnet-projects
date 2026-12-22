// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A MAC algorithm as a consumer would supply one.</summary>
internal sealed class FakeMac(string name) : ISshMacAlgorithm
{
	public string Name => name;

	public int KeyLength => 32;

	public int TagLength => 32;

	public bool EncryptThenMac => true;

	public ISshMac Create(ReadOnlySpan<byte> key) => throw new InvalidOperationException("Not used by these tests.");
}
