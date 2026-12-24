// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>AES and three-key triple DES in CBC mode.</summary>
/// <remarks>
/// <para>
/// One IV runs through all packets of a direction: the last block of one is the IV of the next. It can be seen before
/// the next packet is sent, which <see cref="ExposesNextIv"/> tells the libraries.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.3; RFC 4251 section 9.3.1.
/// </para>
/// </remarks>
internal sealed class SshCbcCipher : ISshCipherAlgorithm
{
	private const int AES_BLOCK = 16;
	private const int TRIPLE_DES_BLOCK = 8;
	private const int TRIPLE_DES_KEY = 24;

	private readonly bool _tripleDes;

	private SshCbcCipher(string name, int keyLength, int blockSize, bool tripleDes)
	{
		Name = name;
		KeyLength = keyLength;
		BlockSize = blockSize;
		_tripleDes = tripleDes;
	}

	public string Name { get; }

	public int KeyLength { get; }

	public int IvLength => BlockSize;

	public int BlockSize { get; }

	public SshCipherMacMode MacMode => SshCipherMacMode.Separate;

	public int TagLength => 0;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.EncryptedWithPacket;

	public bool AlignsLengthField => true;

	public bool ExposesNextIv => true;

	public bool RequiresStrictKeyExchange => false;

	public static SshCbcCipher Aes(string name, int keyLength) => new(name, keyLength, AES_BLOCK, tripleDes: false);

	public static SshCbcCipher TripleDes() =>
		new(SshLegacyAlgorithmNames.TRIPLE_DES_CBC, TRIPLE_DES_KEY, TRIPLE_DES_BLOCK, tripleDes: true);

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Create(key, iv);

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => Create(key, iv);

	[SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "3des-cbc is a legacy cipher that a consumer adds.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The direction owns and disposes the algorithm.")]
	private Direction Create(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		if (key.Length != KeyLength)
		{
			throw new ArgumentException($"The key of {Name} has {KeyLength} bytes.", nameof(key));
		}

		if (iv.Length != BlockSize)
		{
			throw new ArgumentException($"The IV of {Name} has {BlockSize} bytes.", nameof(iv));
		}

		SymmetricAlgorithm algorithm = _tripleDes ? TripleDES.Create() : System.Security.Cryptography.Aes.Create();

		try
		{
			algorithm.SetKey(key);
		}
		catch (CryptographicException)
		{
			algorithm.Dispose();

			throw;
		}

		return new Direction(algorithm, iv);
	}

	private sealed class Direction(SymmetricAlgorithm algorithm, ReadOnlySpan<byte> iv) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		private readonly byte[] _chain = iv.ToArray();

		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag)
		{
			algorithm.EncryptCbc(packet, _chain, packet, PaddingMode.None);
			packet[^_chain.Length..].CopyTo(_chain);
		}

		// The chain stays where it is: the block is decrypted again with the rest of the packet.
		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix)
		{
			Span<byte> block = stackalloc byte[AES_BLOCK];
			block = block[.._chain.Length];
			algorithm.DecryptCbc(prefix[..block.Length], _chain, block, PaddingMode.None);

			uint length = BinaryPrimitives.ReadUInt32BigEndian(block);
			CryptographicOperations.ZeroMemory(block);

			return length;
		}

		// CBC authenticates nothing; the MAC beside it does.
		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			Span<byte> next = stackalloc byte[AES_BLOCK];
			next = next[.._chain.Length];
			packet[^next.Length..].CopyTo(next);
			algorithm.DecryptCbc(packet, _chain, packet, PaddingMode.None);
			next.CopyTo(_chain);

			return true;
		}

		public void Dispose()
		{
			algorithm.Dispose();
			CryptographicOperations.ZeroMemory(_chain);
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshCbcCipher other && other.Name == Name && other.KeyLength == KeyLength && other.BlockSize == BlockSize && other._tripleDes == _tripleDes;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
