// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Algorithms.Experimental.MlDsa;

/// <summary>The wire forms the ML-DSA keys and the composite keys share: a name and one string.</summary>
/// <remarks>Specification: draft-sfluhrer-ssh-mldsa-08 sections 4 and 7; draft-ietf-sshm-composite-sigs-01 section 4.</remarks>
internal static class SshPostQuantumEncoding
{
	/// <summary>Writes a name and a value.</summary>
	public static byte[] Blob(string name, ReadOnlySpan<byte> value)
	{
		ArrayBufferWriter<byte> buffer = new(value.Length + name.Length + (2 * sizeof(uint)));
		SshDataWriter writer = new(buffer);
		writer.WriteString(name);
		writer.WriteString(value);

		return buffer.WrittenSpan.ToArray();
	}

	public static SshPublicKey PublicKey(string name, ReadOnlySpan<byte> value) => new() { KeyType = name, Blob = Blob(name, value) };

	/// <summary>Reads a blob of this name that holds one string and nothing more.</summary>
	public static bool TryRead(ReadOnlySpan<byte> blob, string name, out ReadOnlySpan<byte> value)
	{
		value = default;

		try
		{
			SshDataReader reader = new(blob);

			if (reader.ReadName() != name)
			{
				return false;
			}

			ReadOnlySpan<byte> read = reader.ReadString();

			if (reader.Remaining != 0)
			{
				return false;
			}

			value = read;

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	/// <summary>
	/// Writes two strings, which is what an agent is given after the key type. The result is made at its size, so no
	/// buffer keeps a part of the private value behind.
	/// </summary>
	public static byte[] AgentForm(ReadOnlySpan<byte> publicValue, ReadOnlySpan<byte> privateValue)
	{
		byte[] form = new byte[(2 * sizeof(uint)) + publicValue.Length + privateValue.Length];
		BinaryPrimitives.WriteUInt32BigEndian(form, (uint)publicValue.Length);
		publicValue.CopyTo(form.AsSpan(sizeof(uint)));
		Span<byte> second = form.AsSpan(sizeof(uint) + publicValue.Length);
		BinaryPrimitives.WriteUInt32BigEndian(second, (uint)privateValue.Length);
		privateValue.CopyTo(second[sizeof(uint)..]);

		return form;
	}

	public static SshKeyException Damaged(string message, Exception? inner = null) => new(message, inner) { Failure = SshKeyFailure.Malformed };

	public static SshKeyException NoExport(Exception inner) => new("The key cannot be exported.", inner) { Failure = SshKeyFailure.Unsupported };

	public static SshKeyException OtherAlgorithm(string algorithm) =>
		new($"This key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported };
}
