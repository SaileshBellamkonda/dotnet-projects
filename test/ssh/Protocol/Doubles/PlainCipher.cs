// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A cipher that changes nothing: its packets stay readable and keep the cleartext framing, so a scripted peer can go on
/// after NEWKEYS. It records the sequence numbers and keys it is given.
/// </summary>
internal sealed class PlainCipher(string name) : ISshCipherAlgorithm
{
	public CryptoLog? Log { get; init; }

	public string Name => name;

	public int KeyLength => 16;

	public int IvLength => 8;

	public int BlockSize { get; init; } = 8;

	public SshCipherMacMode MacMode { get; init; } = SshCipherMacMode.Integrated;

	public int TagLength => 0;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	public bool AlignsLengthField => true;

	public bool ExposesNextIv { get; init; }

	/// <summary>Gets a value indicating whether every packet fails to decrypt.</summary>
	public bool Refuses { get; init; }

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		Log?.Keys.Enqueue((name, true, Convert.ToHexString(key) + Convert.ToHexString(iv)));

		return new Transform(name, Log, Refuses, outbound: true);
	}

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv)
	{
		Log?.Keys.Enqueue((name, false, Convert.ToHexString(key) + Convert.ToHexString(iv)));

		return new Transform(name, Log, Refuses, outbound: false);
	}

	private sealed class Transform(string name, CryptoLog? log, bool refuses, bool outbound) : ISshPacketEncryptor, ISshPacketDecryptor
	{
		public void Encrypt(uint sequenceNumber, Span<byte> packet, Span<byte> tag) => log?.Packets.Enqueue((name, true, sequenceNumber, packet[5]));

		public uint ReadPacketLength(uint sequenceNumber, ReadOnlySpan<byte> prefix) => throw new InvalidOperationException("The length of this cipher travels in clear.");

		public bool TryDecrypt(uint sequenceNumber, Span<byte> packet, ReadOnlySpan<byte> tag)
		{
			log?.Packets.Enqueue((name, false, sequenceNumber, packet[5]));

			return !refuses;
		}

		public void Dispose() => log?.Disposed.Enqueue((name, outbound));
	}
}
