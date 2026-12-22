// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The AES-GCM ciphers, under their RFC names and under the names of the draft.</summary>
/// <remarks>Specification: RFC 5647 sections 5 to 7; draft-miller-sshm-aes-gcm-01 section 2.</remarks>
public sealed class SshAesGcmCipher : ISshCipherAlgorithm
{
	private SshAesGcmCipher()
	{
	}

	/// <summary>Gets <c>AEAD_AES_128_GCM</c>.</summary>
	/// <value>It is negotiated only together with the MAC of the same name.</value>
	public static SshAesGcmCipher AeadAes128 => throw new NotImplementedException();

	/// <summary>Gets <c>AEAD_AES_256_GCM</c>.</summary>
	/// <value>It is negotiated only together with the MAC of the same name.</value>
	public static SshAesGcmCipher AeadAes256 => throw new NotImplementedException();

	/// <summary>Gets <c>aes128-gcm</c>.</summary>
	/// <value>The MAC lists are ignored when it is chosen.</value>
	[Experimental("GBSSH004", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/aes-gcm-draft-names.html")]
	public static SshAesGcmCipher Aes128 => throw new NotImplementedException();

	/// <summary>Gets <c>aes256-gcm</c>.</summary>
	/// <value>The MAC lists are ignored when it is chosen.</value>
	[Experimental("GBSSH004", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/aes-gcm-draft-names.html")]
	public static SshAesGcmCipher Aes256 => throw new NotImplementedException();

	/// <summary>Gets <c>aes128-gcm@openssh.com</c>.</summary>
	/// <value>The MAC lists are ignored when it is chosen.</value>
	[Experimental("GBSSH004", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/aes-gcm-draft-names.html")]
	public static SshAesGcmCipher Aes128PrivateName => throw new NotImplementedException();

	/// <summary>Gets <c>aes256-gcm@openssh.com</c>.</summary>
	/// <value>The MAC lists are ignored when it is chosen.</value>
	[Experimental("GBSSH004", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/aes-gcm-draft-names.html")]
	public static SshAesGcmCipher Aes256PrivateName => throw new NotImplementedException();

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
