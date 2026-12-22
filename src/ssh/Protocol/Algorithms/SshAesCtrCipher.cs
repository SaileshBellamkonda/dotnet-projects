// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The AES ciphers in counter mode.</summary>
/// <remarks>Specification: RFC 4344 section 4.</remarks>
public sealed class SshAesCtrCipher : ISshCipherAlgorithm
{
	private SshAesCtrCipher()
	{
	}

	/// <summary>Gets <c>aes128-ctr</c>.</summary>
	/// <value>A 16-byte key.</value>
	public static SshAesCtrCipher Aes128 => throw new NotImplementedException();

	/// <summary>Gets <c>aes192-ctr</c>.</summary>
	/// <value>A 24-byte key.</value>
	public static SshAesCtrCipher Aes192 => throw new NotImplementedException();

	/// <summary>Gets <c>aes256-ctr</c>.</summary>
	/// <value>A 32-byte key.</value>
	public static SshAesCtrCipher Aes256 => throw new NotImplementedException();

	/// <inheritdoc />
	public string Name => throw new NotImplementedException();

	/// <inheritdoc />
	public int KeyLength => throw new NotImplementedException();

	/// <inheritdoc />
	public int IvLength => throw new NotImplementedException();

	/// <inheritdoc />
	public int BlockSize => throw new NotImplementedException();

	/// <inheritdoc />
	public SshCipherMacMode MacMode => throw new NotImplementedException();

	/// <inheritdoc />
	public int TagLength => throw new NotImplementedException();

	/// <inheritdoc />
	public SshPacketLengthEncoding LengthEncoding => throw new NotImplementedException();

	/// <inheritdoc />
	public bool AlignsLengthField => throw new NotImplementedException();

	/// <inheritdoc />
	public bool ExposesNextIv => throw new NotImplementedException();

	/// <inheritdoc />
	public bool RequiresStrictKeyExchange => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new NotImplementedException();

	/// <inheritdoc />
	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new NotImplementedException();
}
