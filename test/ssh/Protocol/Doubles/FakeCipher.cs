// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A cipher as a consumer would supply one; it encrypts nothing.</summary>
internal sealed class FakeCipher(string name) : ISshCipherAlgorithm
{
	public string Name => name;

	public int KeyLength => 32;

	public int IvLength => 12;

	public int BlockSize => 16;

	public SshCipherMacMode MacMode { get; init; } = SshCipherMacMode.Separate;

	public int TagLength => 0;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.EncryptedWithPacket;

	public bool AlignsLengthField => true;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new InvalidOperationException("Not used by these tests.");

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new InvalidOperationException("Not used by these tests.");
}
