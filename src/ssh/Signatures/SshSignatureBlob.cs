// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Signatures;

/// <summary>The binary form of a signature, and the bytes that are signed.</summary>
/// <remarks>Specification: draft-ietf-sshm-sshsig-format-00 sections 4 and 5.</remarks>
internal sealed record SshSignatureBlob(byte[] PublicKey, byte[] Namespace, string Hash, byte[] Reserved, byte[] Signature)
{
	private const uint VERSION = 1;

	private static ReadOnlySpan<byte> Magic => "SSHSIG"u8;

	// What the key signs: the magic keeps it apart from anything signed during authentication.
	public static byte[] SignedData(ReadOnlySpan<byte> signatureNamespace, ReadOnlySpan<byte> reserved, string hash, ReadOnlySpan<byte> digest)
	{
		ArrayBufferWriter<byte> buffer = new();
		buffer.Write(Magic);
		SshDataWriter writer = new(buffer);
		writer.WriteString(signatureNamespace);
		writer.WriteString(reserved);
		writer.WriteString(hash);
		writer.WriteString(digest);

		return buffer.WrittenSpan.ToArray();
	}

	public byte[] Write()
	{
		ArrayBufferWriter<byte> buffer = new();
		buffer.Write(Magic);
		SshDataWriter writer = new(buffer);
		writer.WriteUInt32(VERSION);
		writer.WriteString(PublicKey);
		writer.WriteString(Namespace);
		writer.WriteString(Reserved);
		writer.WriteString(Hash);
		writer.WriteString(Signature);

		return buffer.WrittenSpan.ToArray();
	}

	public static SshSignatureBlob Read(ReadOnlySpan<byte> blob)
	{
		if (!blob.StartsWith(Magic))
		{
			throw Damaged("The data is no SSH signature.");
		}

		try
		{
			SshDataReader reader = new(blob[Magic.Length..]);

			// What a later version means is not known here, so nothing of it is read.
			if (reader.ReadUInt32() != VERSION)
			{
				throw new SshSignatureFileException("The signature has a version that is not supported.")
				{
					Failure = SshSignatureFileFailure.UnsupportedVersion,
				};
			}

			byte[] publicKey = reader.ReadString().ToArray();
			byte[] signatureNamespace = reader.ReadString().ToArray();
			byte[] reserved = reader.ReadString().ToArray();
			string hash = reader.ReadName();
			byte[] signature = reader.ReadString().ToArray();

			return reader.Remaining == 0
				? new SshSignatureBlob(publicKey, signatureNamespace, hash, reserved, signature)
				: throw Damaged("Data follows the signature.");
		}
		catch (SshException exception) when (exception is not SshSignatureFileException)
		{
			throw Damaged("The signature is cut short or a field of it is wrong.", exception);
		}
	}

	// The algorithm name at the head of a signature as SSH encodes it.
	public static string AlgorithmOf(ReadOnlySpan<byte> signature)
	{
		try
		{
			SshDataReader reader = new(signature);

			return reader.ReadName();
		}
		catch (SshException exception)
		{
			throw Damaged("The signature does not name its algorithm.", exception);
		}
	}

	private static SshSignatureFileException Damaged(string message, Exception? inner = null) =>
		new(message, inner) { Failure = SshSignatureFileFailure.Malformed };
}
