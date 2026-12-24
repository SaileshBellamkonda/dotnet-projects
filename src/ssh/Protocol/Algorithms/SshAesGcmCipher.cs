// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The AES-GCM ciphers, under their RFC names and under the names of the draft.</summary>
/// <remarks>
/// <para>
/// The libraries offer the RFC names and the two names that end in <c>@openssh.com</c>. An application adds
/// <c>aes128-gcm</c> and <c>aes256-gcm</c>, which are experimental.
/// </para>
/// <para>
/// Specification: RFC 5647 sections 5 to 7; draft-miller-sshm-aes-gcm-01 section 2.
/// </para>
/// </remarks>
public sealed class SshAesGcmCipher : ISshCipherAlgorithm
{
	private const int NONCE = 12;
	private const int TAG = 16;
	private const int BLOCK = 16;

	private SshAesGcmCipher(string name, int keyLength, SshCipherMacMode macMode)
	{
		Name = name;
		KeyLength = keyLength;
		MacMode = macMode;
	}

	/// <summary>Gets <c>AEAD_AES_128_GCM</c>.</summary>
	/// <value>It is negotiated only together with the MAC of the same name.</value>
	public static SshAesGcmCipher AeadAes128 { get; } = new(SshCipherNames.AEAD_AES_128_GCM, 16, SshCipherMacMode.IntegratedSameName);

	/// <summary>Gets <c>AEAD_AES_256_GCM</c>.</summary>
	/// <value>It is negotiated only together with the MAC of the same name.</value>
	public static SshAesGcmCipher AeadAes256 { get; } = new(SshCipherNames.AEAD_AES_256_GCM, 32, SshCipherMacMode.IntegratedSameName);

	/// <summary>Gets <c>aes128-gcm</c>.</summary>
	/// <value>The MAC lists are ignored when it is chosen.</value>
	[Experimental("GBSSH004", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/aes-gcm-draft-names.html")]
	public static SshAesGcmCipher Aes128 { get; } = new("aes128-gcm", 16, SshCipherMacMode.Integrated);

	/// <summary>Gets <c>aes256-gcm</c>.</summary>
	/// <value>The MAC lists are ignored when it is chosen.</value>
	[Experimental("GBSSH004", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/aes-gcm-draft-names.html")]
	public static SshAesGcmCipher Aes256 { get; } = new("aes256-gcm", 32, SshCipherMacMode.Integrated);

	/// <summary>Gets <c>aes128-gcm@openssh.com</c>.</summary>
	/// <value>The libraries offer it by default. The MAC lists are ignored when it is chosen.</value>
	// Gap ALG-G11.
	public static SshAesGcmCipher Aes128PrivateName { get; } = new(SshCipherNames.AES128_GCM_PRIVATE_NAME, 16, SshCipherMacMode.Integrated);

	/// <summary>Gets <c>aes256-gcm@openssh.com</c>.</summary>
	/// <value>The libraries offer it by default. The MAC lists are ignored when it is chosen.</value>
	public static SshAesGcmCipher Aes256PrivateName { get; } = new(SshCipherNames.AES256_GCM_PRIVATE_NAME, 32, SshCipherMacMode.Integrated);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public int KeyLength { get; }

	/// <inheritdoc />
	public int IvLength => NONCE;

	/// <inheritdoc />
	public int BlockSize => BLOCK;

	/// <inheritdoc />
	public SshCipherMacMode MacMode { get; }

	/// <inheritdoc />
	public int TagLength => TAG;

	/// <inheritdoc />
	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	/// <inheritdoc />
	public bool AlignsLengthField => false;

	/// <inheritdoc />
	public bool ExposesNextIv => false;

	/// <inheritdoc />
	public bool RequiresStrictKeyExchange => false;

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the key or the IV has another length than the cipher's.</exception>
	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Create(key, iv);

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the key or the IV has another length than the cipher's.</exception>
	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Create(key, iv);

	private Direction Create(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		if (key.Length != KeyLength)
		{
			throw new ArgumentException($"The key of {Name} has {KeyLength} bytes.", nameof(key));
		}

		if (iv.Length != NONCE)
		{
			throw new ArgumentException($"The IV of {Name} has {NONCE} bytes.", nameof(iv));
		}

		return new Direction(key, iv);
	}

	// One direction under one key. The IV is a fixed field of 4 bytes and an invocation counter of 8, which goes up by
	// one for each packet (RFC 5647 section 7.1). Rekeying, long before the counter comes round, is the transport's part.
	private sealed class Direction : ISshPacketEncryptor, ISshPacketDecryptor
	{
		private const int FIXED = 4;
		private const int LENGTH = sizeof(uint);

		private readonly AesGcm _gcm;
		private readonly byte[] _nonce;

		public Direction(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
		{
			_gcm = new AesGcm(key, TAG);
			_nonce = iv.ToArray();
		}

		// The length is the associated data and stays in clear (RFC 5647 section 7.3).
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			Span<byte> body = packet[LENGTH..];
			_gcm.Encrypt(_nonce, body, body, tag, packet[..LENGTH]);
			Advance();
		}

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => BinaryPrimitives.ReadUInt32BigEndian(prefix);

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			Span<byte> body = packet[LENGTH..];

			try
			{
				// .NET clears the output when the tag is wrong, so no plaintext is released.
				_gcm.Decrypt(_nonce, body, tag, body, packet[..LENGTH]);
			}
			catch (AuthenticationTagMismatchException)
			{
				return false;
			}

			Advance();

			return true;
		}

		public void Dispose()
		{
			_gcm.Dispose();
			CryptographicOperations.ZeroMemory(_nonce);
		}

		private void Advance()
		{
			// Gap ALG-G12.
			Span<byte> counter = _nonce.AsSpan(FIXED);
			BinaryPrimitives.WriteUInt64BigEndian(counter, unchecked(BinaryPrimitives.ReadUInt64BigEndian(counter) + 1));
		}
	}
}
