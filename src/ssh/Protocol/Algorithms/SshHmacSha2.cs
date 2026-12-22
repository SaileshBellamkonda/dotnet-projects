// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>The HMAC-SHA-2 MAC algorithms.</summary>
/// <remarks>Specification: RFC 4253 section 6.4; RFC 6668 section 2.</remarks>
public sealed class SshHmacSha2 : ISshMacAlgorithm
{
	private readonly HashAlgorithmName _hash;

	private SshHmacSha2(string name, HashAlgorithmName hash, int length)
	{
		Name = name;
		_hash = hash;
		KeyLength = length;
	}

	/// <summary>Gets <c>hmac-sha2-256</c>.</summary>
	/// <value>A 32-byte key and a 32-byte tag.</value>
	public static SshHmacSha2 Sha256 { get; } = new("hmac-sha2-256", HashAlgorithmName.SHA256, HMACSHA256.HashSizeInBytes);

	/// <summary>Gets <c>hmac-sha2-512</c>.</summary>
	/// <value>A 64-byte key and a 64-byte tag.</value>
	public static SshHmacSha2 Sha512 { get; } = new("hmac-sha2-512", HashAlgorithmName.SHA512, HMACSHA512.HashSizeInBytes);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public int KeyLength { get; }

	/// <inheritdoc />
	public int TagLength => KeyLength;

	/// <inheritdoc />
	public bool EncryptThenMac => false;

	/// <inheritdoc />
	/// <exception cref="ArgumentException">Thrown when the key does not have <see cref="KeyLength"/> bytes.</exception>
	public ISshMac Create(ReadOnlySpan<byte> key)
	{
		if (key.Length != KeyLength)
		{
			throw new ArgumentException($"The key of {Name} has {KeyLength} bytes.", nameof(key));
		}

		return new Mac(_hash, key);
	}

	private sealed class Mac : ISshMac
	{
		private readonly IncrementalHash _hmac;

		// IncrementalHash keeps its own copy of the key and releases it when disposed.
		public Mac(HashAlgorithmName hash, ReadOnlySpan<byte> key) => _hmac = IncrementalHash.CreateHMAC(hash, key);

		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			Span<byte> number = stackalloc byte[sizeof(uint)];
			BinaryPrimitives.WriteUInt32BigEndian(number, sequenceNumber);
			_hmac.AppendData(number);
			_hmac.AppendData(packet);
			_hmac.GetHashAndReset(tag);
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag)
		{
			Span<byte> expected = stackalloc byte[HMACSHA512.HashSizeInBytes];
			expected = expected[.._hmac.HashLengthInBytes];
			Compute(sequenceNumber, packet, expected);
			bool equal = CryptographicOperations.FixedTimeEquals(expected, tag);
			CryptographicOperations.ZeroMemory(expected);

			return equal;
		}

		public void Dispose() => _hmac.Dispose();
	}
}
