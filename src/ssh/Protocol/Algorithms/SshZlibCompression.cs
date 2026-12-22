// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>zlib compression, from the start or once authentication has succeeded. Neither is offered by default.</summary>
/// <remarks>
/// <para>
/// The stream of one direction spans its packets, and every packet is flushed so that it can be decompressed when it
/// arrives. New keys start a new stream.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.2; draft-miller-secsh-compression-delayed-00 section 3.
/// </para>
/// </remarks>
public sealed class SshZlibCompression : ISshCompressionAlgorithm
{
	private SshZlibCompression()
	{
	}

	/// <summary>Gets <c>zlib</c>.</summary>
	/// <value>Compression from the first packet after the key exchange.</value>
	public static SshZlibCompression Zlib => throw new NotImplementedException();

	/// <summary>Gets <c>zlib@openssh.com</c>.</summary>
	/// <value>Compression from the first packet after authentication has succeeded.</value>
	[Experimental("GBSSH003", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/delayed-compression.html")]
	public static SshZlibCompression Delayed => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public bool StartsAfterAuthentication => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshCompressor CreateCompressor() => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshDecompressor CreateDecompressor() => throw new NotImplementedException();
}
