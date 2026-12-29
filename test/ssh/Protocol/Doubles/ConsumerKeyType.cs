// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// A key type as a consumer could plug it in: its blob is its name and a value, its private form is a PKCS #8 structure
/// under a private object identifier, and only the value goes into a fingerprint.
/// </summary>
internal sealed class ConsumerKeyType : ISshKeyType
{
	public const string NAME = "key@goldbull.test";

	private const string OBJECT_IDENTIFIER = "1.3.6.1.4.1.55555.1";

	public string Name => NAME;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob)
	{
		PeerDataReader reader = new(blob.ToArray());

		return reader.ReadText() == NAME && reader.ReadString().Length == 32 && reader.Remaining == 0;
	}

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey)
	{
		PeerDataReader reader = new(publicKey.Blob);
		reader.ReadText();

		return reader.ReadString();
	}

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo)
	{
		AsnReader info = new AsnReader(privateKeyInfo.ToArray(), AsnEncodingRules.DER).ReadSequence();
		info.ReadInteger();

		return info.ReadSequence().ReadObjectIdentifier() == OBJECT_IDENTIFIER ? new Key(info.ReadOctetString()) : null;
	}

	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) =>
		throw new NotSupportedException("The tests use no agent.");

	/// <summary>A private key of this type; the value of 32 bytes is all of it.</summary>
	internal sealed class Key(byte[] value) : ISshPrivateKey
	{
		public SshPublicKey PublicKey { get; } = new() { KeyType = NAME, Blob = new PeerDataWriter().WriteString(NAME).WriteString(value).ToArray() };

		public IReadOnlyList<string> Algorithms { get; } = [NAME];

		public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException("The tests sign nothing with it.");

		public Memory<byte> ExportPkcs8PrivateKey()
		{
			AsnWriter writer = new(AsnEncodingRules.DER);

			using (writer.PushSequence())
			{
				writer.WriteInteger(0);

				using (writer.PushSequence())
				{
					writer.WriteObjectIdentifier(OBJECT_IDENTIFIER);
				}

				writer.WriteOctetString(value);
			}

			return writer.Encode();
		}

		public Memory<byte> ExportAgentPrivateKey() => throw new NotSupportedException("The tests use no agent.");

		public void Dispose()
		{
		}
	}
}
