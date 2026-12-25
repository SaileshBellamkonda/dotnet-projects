// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Protocol.Fuzzing;

/// <summary>
/// A cipher that leaves every byte as it is, in any framing a cipher can declare, so that the reader is fuzzed behind
/// its decryption. It can refuse a packet or throw, as a plugged-in cipher may.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fuzz case has to come out the same from its seed.")]
internal sealed class FuzzCipher(Random random) : ISshCipherAlgorithm, ISshPacketDecryptor
{
	public string Name => "fuzz@tests.invalid";

	public int KeyLength => 16;

	public int IvLength => 16;

	public int BlockSize { get; init; } = 8;

	public SshCipherMacMode MacMode { get; init; }

	public int TagLength { get; init; }

	public SshPacketLengthEncoding LengthEncoding { get; init; }

	public bool AlignsLengthField { get; init; } = true;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	/// <summary>Gets one in how many packets is refused or throws; 0 for never.</summary>
	public int FailureRate { get; init; }

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new NotSupportedException();

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => this;

	public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => Fails() ? throw new InvalidOperationException("The cipher failed.") : BinaryPrimitives.ReadUInt32BigEndian(prefix);

	public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag) =>
		!Fails() || (random.Next(2) == 0 ? false : throw new InvalidOperationException("The cipher failed."));

	public void Dispose()
	{
	}

	private bool Fails() => FailureRate > 0 && random.Next(FailureRate) == 0;
}

/// <summary>A MAC that accepts every tag.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class FuzzMac(int tagLength, bool encryptThenMac) : ISshMacAlgorithm, ISshMac
{
	public string Name => "fuzz-mac@tests.invalid";

	public int KeyLength => 16;

	public int TagLength => tagLength;

	public bool EncryptThenMac => encryptThenMac;

	public ISshMac Create(ReadOnlySpan<byte> key) => this;

	public void Compute(uint sequenceNumber, ReadOnlySpan<byte> packet, Span<byte> tag) => tag.Clear();

	public bool Verify(uint sequenceNumber, ReadOnlySpan<byte> packet, ReadOnlySpan<byte> tag) => true;

	public void Dispose()
	{
	}
}
