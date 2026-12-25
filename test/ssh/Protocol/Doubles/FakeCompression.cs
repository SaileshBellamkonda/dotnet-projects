// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A compression method as a consumer would supply one.</summary>
internal sealed class FakeCompression(string name) : ISshCompressionAlgorithm
{
	public string Name => name;

	public bool StartsAfterAuthentication => false;

	public ISshCompressor CreateCompressor() => throw new InvalidOperationException("Not used by these tests.");

	public ISshDecompressor CreateDecompressor() => throw new InvalidOperationException("Not used by these tests.");
}
