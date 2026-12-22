// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The HMAC-SHA-2 MAC algorithms.</summary>
/// <remarks>Specification: RFC 4253 section 6.4; RFC 6668 section 2.</remarks>
public sealed class SshHmacSha2 : ISshMacAlgorithm
{
	private SshHmacSha2()
	{
	}

	/// <summary>Gets <c>hmac-sha2-256</c>.</summary>
	/// <value>A 32-byte key and a 32-byte tag.</value>
	public static SshHmacSha2 Sha256 => throw new NotImplementedException();

	/// <summary>Gets <c>hmac-sha2-512</c>.</summary>
	/// <value>A 64-byte key and a 64-byte tag.</value>
	public static SshHmacSha2 Sha512 => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public int KeyLength => throw new NotImplementedException();

	/// <inheritdoc />
	public int TagLength => throw new NotImplementedException();

	/// <inheritdoc />
	public bool EncryptThenMac => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshMac Create(ReadOnlySpan<byte> key) => throw new NotImplementedException();
}
