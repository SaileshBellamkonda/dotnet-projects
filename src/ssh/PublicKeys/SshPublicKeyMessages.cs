// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>A request and its answer as the network process and the monitor pass them.</summary>
/// <remarks>
/// <para>
/// The monitor reads this and no packet of a client. What it reads comes from a process that may be hostile, so it holds
/// the attributes to the maximum of the settings and takes no trailing data.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal static class SshPublicKeyMessages
{
	public static ReadOnlyMemory<byte> Write(SshPublicKeyCall call)
	{
		ArrayBufferWriter<byte> message = new();
		SshDataWriter writer = new(message);
		writer.WriteUInt32((uint)call.Version);
		writer.WriteString(call.Name);
		writer.WriteBoolean(call.Request is not null);

		if (call.Request is { } request)
		{
			writer.WriteString(request.Format);
			writer.WriteString(request.Blob);
			writer.WriteBoolean(request.Overwrite);
			writer.WriteUInt32((uint)request.Attributes.Count);

			foreach (SshAuthorizedKeyOption attribute in request.Attributes)
			{
				writer.WriteString(attribute.Name);
				writer.WriteString(attribute.Value);
				writer.WriteBoolean(attribute.IsCritical);
			}
		}

		return message.WrittenMemory;
	}

	/// <summary>Reads a request.</summary>
	/// <exception cref="SshException">Thrown when the message is not as written.</exception>
	public static SshPublicKeyCall ReadCall(ReadOnlySpan<byte> message, int maximumAttributes)
	{
		SshDataReader reader = new(message);
		uint version = reader.ReadUInt32();
		string name = reader.ReadText();
		SshPublicKeyRequest? request = null;

		if (reader.ReadBoolean())
		{
			string format = reader.ReadText();
			byte[] blob = reader.ReadString().ToArray();
			bool overwrite = reader.ReadBoolean();
			uint count = reader.ReadUInt32();

			if (count > (uint)maximumAttributes)
			{
				throw Malformed();
			}

			List<SshAuthorizedKeyOption> attributes = [];

			for (uint index = 0; index < count; index++)
			{
				string attribute = reader.ReadName();
				string value = reader.ReadText();
				attributes.Add(new SshAuthorizedKeyOption(attribute, value, reader.ReadBoolean()));
			}

			request = SshPublicKeyRequest.Create(name, format, blob, overwrite, attributes);
		}

		return reader.Remaining == 0 && version <= int.MaxValue ? new SshPublicKeyCall(name, (int)version, request) : throw Malformed();
	}

	public static ReadOnlyMemory<byte> Write(SshPublicKeyAnswer answer)
	{
		ArrayBufferWriter<byte> message = new();
		SshDataWriter writer = new(message);
		writer.WriteUInt32((uint)answer.Status);
		writer.WriteUInt32((uint)answer.Entries.Count);

		foreach (ArrayBufferWriter<byte> entry in answer.Entries)
		{
			writer.WriteString(entry.WrittenSpan);
		}

		return message.WrittenMemory;
	}

	/// <summary>Reads an answer of the monitor.</summary>
	/// <exception cref="SshException">Thrown when the message is not as written.</exception>
	public static SshPublicKeyAnswer ReadAnswer(ReadOnlySpan<byte> message)
	{
		SshDataReader reader = new(message);
		SshPublicKeyStatus status = (SshPublicKeyStatus)reader.ReadUInt32();
		uint count = reader.ReadUInt32();
		List<ArrayBufferWriter<byte>> entries = [];

		for (uint index = 0; index < count; index++)
		{
			ArrayBufferWriter<byte> entry = new();
			entry.Write(reader.ReadString());
			entries.Add(entry);
		}

		return reader.Remaining == 0 ? new SshPublicKeyAnswer(status, entries) : throw Malformed();
	}

	private static SshException Malformed() => new("A message of the public key subsystem is not as written.");
}
