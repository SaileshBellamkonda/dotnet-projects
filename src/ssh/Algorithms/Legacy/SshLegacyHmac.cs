// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>HMAC with SHA-1 or MD5, in full or cut to 96 bits.</summary>
/// <remarks>Specification: RFC 4253 section 6.4.</remarks>
internal sealed class SshLegacyHmac(string name, HashAlgorithmName hash, int keyLength, int tagLength) : ISshMacAlgorithm
{
	public string Name => name;

	public int KeyLength => keyLength;

	public int TagLength => tagLength;

	public bool EncryptThenMac => false;

	public ISshMac Create(ReadOnlySpan<byte> key) => key.Length == keyLength
		? new Mac(hash, key, tagLength)
		: throw new ArgumentException($"The key of {name} has {keyLength} bytes.", nameof(key));

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "The legacy MACs are what a consumer adds.")]
	[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "The legacy MACs are what a consumer adds.")]
	private sealed class Mac(HashAlgorithmName hash, ReadOnlySpan<byte> key, int tagLength) : ISshMac
	{
		// IncrementalHash keeps its own copy of the key and releases it when disposed.
		private readonly IncrementalHash _hmac = IncrementalHash.CreateHMAC(hash, key);

		public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag)
		{
			Span<byte> number = stackalloc byte[sizeof(uint)];
			BinaryPrimitives.WriteUInt32BigEndian(number, sequenceNumber);
			Span<byte> full = stackalloc byte[HMACSHA1.HashSizeInBytes];
			full = full[.._hmac.HashLengthInBytes];
			_hmac.AppendData(number);
			_hmac.AppendData(packet);
			_hmac.GetHashAndReset(full);
			full[..tagLength].CopyTo(tag);
			CryptographicOperations.ZeroMemory(full);
		}

		public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag)
		{
			Span<byte> expected = stackalloc byte[HMACSHA1.HashSizeInBytes];
			expected = expected[..tagLength];
			Compute(sequenceNumber, packet, expected);
			bool equal = CryptographicOperations.FixedTimeEquals(expected, tag);
			CryptographicOperations.ZeroMemory(expected);

			return equal;
		}

		public void Dispose() => _hmac.Dispose();
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshLegacyHmac other && other.Name == Name && other.KeyLength == KeyLength && other.TagLength == TagLength;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
