// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Sftp.Server;

// How the parts of the messages of the files of an account are written and read. Specification: none (GoldBull design).
internal static class SshSftpAccountCoding
{
	private const int EXTENDED = 16;
	private const int EXTENDED_VALUE = 4096;

	public static SshSftpException Malformed() => SshSftpDiskFailure.Of(SshSftpStatusCode.BadMessage);

	public static byte[] Write(int maximum, Action<BinaryWriter> fields)
	{
		using MemoryStream buffer = new();

		using (BinaryWriter writer = new(buffer, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true), leaveOpen: true))
		{
			fields(writer);
		}

		return buffer.Length <= maximum ? buffer.ToArray() : throw Malformed();
	}

	public static T Read<T>(ReadOnlyMemory<byte> message, Func<BinaryReader, T> fields)
	{
		using MemoryStream source = new(message.ToArray(), writable: false);
		using BinaryReader reader = new(source, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true));

		try
		{
			T read = fields(reader);

			return source.Position == source.Length ? read : throw Malformed();
		}
		catch (Exception exception) when (exception is IOException or ArgumentException or FormatException)
		{
			throw Malformed();
		}
	}

	public static void Bytes(BinaryWriter writer, ReadOnlySpan<byte> data)
	{
		writer.Write(data.Length);
		writer.Write(data);
	}

	public static byte[] Bytes(BinaryReader reader, int maximum) => Counted(reader, reader.ReadInt32(), maximum);

	private static byte[] Counted(BinaryReader reader, int length, int maximum) =>
		length >= 0 && length <= maximum && length <= reader.BaseStream.Length - reader.BaseStream.Position
			? reader.ReadBytes(length)
			: throw Malformed();

	// The length is held against what is left before anything is sized by it, which BinaryReader.ReadString does not promise.
	public static string Text(BinaryReader reader) =>
		new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(Counted(reader, reader.Read7BitEncodedInt(), int.MaxValue));

	// Access control lists are not carried: the file system of an account has none to give or take.
	public static void Attributes(BinaryWriter writer, SshSftpAttributes attributes)
	{
		if (attributes.AccessControlList is not null || attributes.ExtendedAttributes.Count > EXTENDED)
		{
			throw SshSftpDiskFailure.Of(SshSftpStatusCode.OperationUnsupported);
		}

		Optional(writer, attributes.Type, static (to, value) => to.Write((int)value));
		Optional(writer, attributes.Size, static (to, value) => to.Write(value));
		Optional(writer, attributes.AllocationSize, static (to, value) => to.Write(value));
		Optional(writer, attributes.UserId, static (to, value) => to.Write(value));
		Optional(writer, attributes.GroupId, static (to, value) => to.Write(value));
		Text(writer, attributes.Owner);
		Text(writer, attributes.Group);
		Optional(writer, attributes.Permissions, static (to, value) => to.Write(value));
		Optional(writer, attributes.AccessTime, static (to, value) => to.Write(value.UtcTicks));
		Optional(writer, attributes.CreateTime, static (to, value) => to.Write(value.UtcTicks));
		Optional(writer, attributes.ModifyTime, static (to, value) => to.Write(value.UtcTicks));
		Optional(writer, attributes.ChangeTime, static (to, value) => to.Write(value.UtcTicks));
		Optional(writer, attributes.AttributeBits, static (to, value) => to.Write((int)value));
		Optional(writer, attributes.ValidAttributeBits, static (to, value) => to.Write((int)value));
		Optional(writer, attributes.TextHint, static (to, value) => to.Write((int)value));
		Text(writer, attributes.MimeType);
		Optional(writer, attributes.LinkCount, static (to, value) => to.Write(value));
		Optional(writer, attributes.UntranslatedName, static (to, value) => Bytes(to, value.Span));
		writer.Write((byte)attributes.ExtendedAttributes.Count);

		foreach (SshSftpExtendedAttribute extended in attributes.ExtendedAttributes)
		{
			writer.Write(extended.Name);
			Bytes(writer, extended.Value.Span);
		}
	}

	public static SshSftpAttributes Attributes(BinaryReader reader)
	{
		SshSftpAttributes attributes = new()
		{
			Type = reader.ReadBoolean() ? (SshSftpFileType)reader.ReadInt32() : null,
			Size = reader.ReadBoolean() ? reader.ReadUInt64() : null,
			AllocationSize = reader.ReadBoolean() ? reader.ReadUInt64() : null,
			UserId = reader.ReadBoolean() ? reader.ReadUInt32() : null,
			GroupId = reader.ReadBoolean() ? reader.ReadUInt32() : null,
			Owner = reader.ReadBoolean() ? Text(reader) : null,
			Group = reader.ReadBoolean() ? Text(reader) : null,
			Permissions = reader.ReadBoolean() ? reader.ReadUInt32() : null,
			AccessTime = Time(reader),
			CreateTime = Time(reader),
			ModifyTime = Time(reader),
			ChangeTime = Time(reader),
			AttributeBits = reader.ReadBoolean() ? (SshSftpAttributeBits)reader.ReadInt32() : null,
			ValidAttributeBits = reader.ReadBoolean() ? (SshSftpAttributeBits)reader.ReadInt32() : null,
			TextHint = reader.ReadBoolean() ? (SshSftpTextHint)reader.ReadInt32() : null,
			MimeType = reader.ReadBoolean() ? Text(reader) : null,
			LinkCount = reader.ReadBoolean() ? reader.ReadUInt32() : null,
			UntranslatedName = reader.ReadBoolean() ? (ReadOnlyMemory<byte>?)Bytes(reader, EXTENDED_VALUE) : null,
		};
		int count = reader.ReadByte();

		if (count > EXTENDED)
		{
			throw Malformed();
		}

		SshSftpExtendedAttribute[] extended = new SshSftpExtendedAttribute[count];

		for (int index = 0; index < count; index++)
		{
			string name = Text(reader);
			extended[index] = new SshSftpExtendedAttribute(name, Bytes(reader, EXTENDED_VALUE));
		}

		return attributes with { ExtendedAttributes = extended };
	}

	public static void Space(BinaryWriter writer, SshSftpSpace space)
	{
		Optional(writer, space.BytesOnDevice, static (to, value) => to.Write(value));
		Optional(writer, space.UnusedBytesOnDevice, static (to, value) => to.Write(value));
		Optional(writer, space.BytesAvailableToUser, static (to, value) => to.Write(value));
		Optional(writer, space.UnusedBytesAvailableToUser, static (to, value) => to.Write(value));
		Optional(writer, space.BytesPerAllocationUnit, static (to, value) => to.Write(value));
	}

	public static SshSftpSpace Space(BinaryReader reader) => new()
	{
		BytesOnDevice = reader.ReadBoolean() ? reader.ReadUInt64() : null,
		UnusedBytesOnDevice = reader.ReadBoolean() ? reader.ReadUInt64() : null,
		BytesAvailableToUser = reader.ReadBoolean() ? reader.ReadUInt64() : null,
		UnusedBytesAvailableToUser = reader.ReadBoolean() ? reader.ReadUInt64() : null,
		BytesPerAllocationUnit = reader.ReadBoolean() ? reader.ReadUInt32() : null,
	};

	public static byte[] Support(SshSftpSupport support) => Write(16, writer =>
	{
		writer.Write(support.AttributeFlags);
		writer.Write(support.AttributeBits);
		writer.Write((uint)support.OpenOptions);
		writer.Write(support.OpenLocks);
		writer.Write(support.Locks);
	});

	public static SshSftpSupport Support(ReadOnlyMemory<byte> data) => Read(data, static reader =>
		new SshSftpSupport(reader.ReadUInt32(), reader.ReadUInt32(), (SshSftpOpenOptions)reader.ReadUInt32(), reader.ReadUInt16(), reader.ReadUInt16()));

	// A resolved path is absolute and holds no part that would lead a rule about a folder elsewhere.
	public static string Resolved(string path) =>
		path == "/" || (path is ['/', ..] && !path.Contains('\0', StringComparison.Ordinal) && path[1..].Split('/').All(static part => part is not ("" or "." or "..")))
			? path
			: throw SshSftpDiskFailure.Of(SshSftpStatusCode.Failure);

	private static void Optional<T>(BinaryWriter writer, T? value, Action<BinaryWriter, T> write)
		where T : struct
	{
		writer.Write(value.HasValue);

		if (value is { } there)
		{
			write(writer, there);
		}
	}

	private static void Text(BinaryWriter writer, string? value)
	{
		writer.Write(value is not null);

		if (value is not null)
		{
			writer.Write(value);
		}
	}

	private static DateTimeOffset? Time(BinaryReader reader)
	{
		if (!reader.ReadBoolean())
		{
			return null;
		}

		long ticks = reader.ReadInt64();

		return ticks >= 0 && ticks <= DateTimeOffset.MaxValue.UtcTicks ? new DateTimeOffset(ticks, TimeSpan.Zero) : throw Malformed();
	}
}
