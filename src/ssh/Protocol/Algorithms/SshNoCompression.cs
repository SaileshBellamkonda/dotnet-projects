// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The <c>none</c> compression, which leaves payloads as they are.</summary>
/// <remarks>Specification: RFC 4253 section 6.2.</remarks>
public sealed class SshNoCompression : ISshCompressionAlgorithm
{
	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public bool StartsAfterAuthentication => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshCompressor CreateCompressor() => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshDecompressor CreateDecompressor() => throw new NotImplementedException();
}
