// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Unicode;

namespace GoldBull.Ssh.Sftp.Protocol;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7.
public static partial class SshSftpCodec
{
	private const int MAXIMUM_HANDLE_LENGTH = 256;

	// The open flags of version 3.
	private const uint READ_FLAG = 0x1;
	private const uint WRITE_FLAG = 0x2;
	private const uint APPEND_FLAG = 0x4;
	private const uint CREATE_FLAG = 0x8;
	private const uint TRUNCATE_FLAG = 0x10;
	private const uint EXCLUSIVE_FLAG = 0x20;
	private const uint OPEN_FLAGS = READ_FLAG | WRITE_FLAG | APPEND_FLAG | CREATE_FLAG | TRUNCATE_FLAG | EXCLUSIVE_FLAG;

	// A name has at least its own length, that of the long name and the flags of the attributes.
	private const int SHORTEST_NAME_ENTRY = 3 * sizeof(uint);

	private static SshSftpMessage ReadVersion3(byte type, ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		if (!IsOfVersion3(type))
		{
			throw Unsupported($"Version 3 has no packet type {type}.");
		}

		uint id = reader.ReadUInt32();

		switch (type)
		{
			case SshSftpPacketTypes.OPEN:
				string path = reader.ReadText();
				(SshSftpAccessModes access, SshSftpOpenDisposition disposition, SshSftpOpenOptions options) = ReadOpenFlags(reader.ReadUInt32());

				return new SshSftpOpenMessage(id, path, new SshSftpOpenRequest
				{
					Access = access,
					Disposition = disposition,
					Options = options,
					Attributes = SshSftpVersion3Attributes.Read(ref reader, packet),
				});

			case SshSftpPacketTypes.CLOSE or SshSftpPacketTypes.FSTAT or SshSftpPacketTypes.READDIR:
				return new SshSftpHandleMessage(id, type, ReadBytes(ref reader, packet));

			case SshSftpPacketTypes.READ:
				return new SshSftpReadMessage(id, ReadBytes(ref reader, packet), reader.ReadUInt64(), reader.ReadUInt32());

			case SshSftpPacketTypes.WRITE:
				return new SshSftpWriteMessage(id, ReadBytes(ref reader, packet), reader.ReadUInt64(), ReadBytes(ref reader, packet));

			case SshSftpPacketTypes.SETSTAT or SshSftpPacketTypes.MKDIR:
				return new SshSftpPathAttributesMessage(id, type, reader.ReadText(), SshSftpVersion3Attributes.Read(ref reader, packet));

			case SshSftpPacketTypes.FSETSTAT:
				return new SshSftpHandleAttributesMessage(id, ReadBytes(ref reader, packet), SshSftpVersion3Attributes.Read(ref reader, packet));

			case SshSftpPacketTypes.RENAME:
				return new SshSftpRenameMessage(id, reader.ReadText(), reader.ReadText(), SshSftpRenameOptions.None);

			case SshSftpPacketTypes.SYMLINK:
				return new SshSftpLinkMessage(id, reader.ReadText(), reader.ReadText(), Symbolic: true);

			case SshSftpPacketTypes.STATUS:
				return ReadStatus(id, ref reader);

			case SshSftpPacketTypes.HANDLE:
				ReadOnlyMemory<byte> handle = ReadBytes(ref reader, packet);

				return handle.Length <= MAXIMUM_HANDLE_LENGTH
					? new SshSftpHandleReplyMessage(id, handle)
					: throw Bad("A handle is longer than 256 bytes.");

			case SshSftpPacketTypes.DATA:
				return new SshSftpDataMessage(id, ReadBytes(ref reader, packet), EndOfFile: false);

			case SshSftpPacketTypes.NAME:
				return new SshSftpNameMessage(id, ReadNames(ref reader, packet), EndOfList: false);

			case SshSftpPacketTypes.ATTRS:
				return new SshSftpAttributesMessage(id, SshSftpVersion3Attributes.Read(ref reader, packet));

			case SshSftpPacketTypes.EXTENDED:
				return new SshSftpExtendedMessage(id, reader.ReadText(), ReadRest(ref reader, packet));

			case SshSftpPacketTypes.EXTENDED_REPLY:
				return new SshSftpExtendedReplyMessage(id, ReadRest(ref reader, packet));

			// The requests that name a path and nothing else.
			default:
				return new SshSftpPathMessage(id, type, reader.ReadText());
		}
	}

	private static bool IsOfVersion3(byte type) => type is (>= SshSftpPacketTypes.OPEN and <= SshSftpPacketTypes.SYMLINK)
		or (>= SshSftpPacketTypes.STATUS and <= SshSftpPacketTypes.ATTRS)
		or SshSftpPacketTypes.EXTENDED or SshSftpPacketTypes.EXTENDED_REPLY;

	private static bool IsPathType(byte type) => type is SshSftpPacketTypes.LSTAT or SshSftpPacketTypes.STAT or SshSftpPacketTypes.OPENDIR
		or SshSftpPacketTypes.REMOVE or SshSftpPacketTypes.RMDIR or SshSftpPacketTypes.REALPATH or SshSftpPacketTypes.READLINK;

	private static (SshSftpAccessModes Access, SshSftpOpenDisposition Disposition, SshSftpOpenOptions Options) ReadOpenFlags(uint flags)
	{
		if ((flags & ~OPEN_FLAGS) != 0)
		{
			throw Bad("An open flag is not one of version 3.");
		}

		bool create = (flags & CREATE_FLAG) != 0;

		if (!create && (flags & (TRUNCATE_FLAG | EXCLUSIVE_FLAG)) != 0)
		{
			throw Bad("An open truncates or excludes without creating.");
		}

		SshSftpAccessModes access = ((flags & READ_FLAG) != 0 ? SshSftpAccessModes.Read : SshSftpAccessModes.None)
			| ((flags & WRITE_FLAG) != 0 ? SshSftpAccessModes.Write : SshSftpAccessModes.None);
		SshSftpOpenDisposition disposition = !create ? SshSftpOpenDisposition.OpenExisting
			: (flags & EXCLUSIVE_FLAG) != 0 ? SshSftpOpenDisposition.CreateNew
			: (flags & TRUNCATE_FLAG) != 0 ? SshSftpOpenDisposition.CreateOrTruncate
			: SshSftpOpenDisposition.OpenOrCreate;

		return (access, disposition, (flags & APPEND_FLAG) != 0 ? SshSftpOpenOptions.Append : SshSftpOpenOptions.None);
	}

	private static uint OpenFlags(SshSftpOpenRequest request)
	{
		if ((request.Options & ~SshSftpOpenOptions.Append) != 0)
		{
			throw Unsupported("Version 3 opens with no other term than appending.");
		}

		uint flags = ((request.Access & SshSftpAccessModes.Read) != 0 ? READ_FLAG : 0)
			| ((request.Access & SshSftpAccessModes.Write) != 0 ? WRITE_FLAG : 0)
			| (request.Options == SshSftpOpenOptions.Append ? APPEND_FLAG : 0);

		return flags | request.Disposition switch
		{
			SshSftpOpenDisposition.OpenExisting => 0,
			SshSftpOpenDisposition.OpenOrCreate => CREATE_FLAG,
			SshSftpOpenDisposition.CreateOrTruncate => CREATE_FLAG | TRUNCATE_FLAG,
			SshSftpOpenDisposition.CreateNew => CREATE_FLAG | EXCLUSIVE_FLAG,
			_ => throw Unsupported("Version 3 cannot truncate a file without also creating a missing one."),
		};
	}

	private static SshSftpStatusMessage ReadStatus(uint id, ref SshDataReader reader)
	{
		uint code = reader.ReadUInt32();

		// Text for people: what of it is not UTF-8 is replaced, and does not lose the result.
		string message = SshSftpText.ReadForPeople(ref reader);
		_ = reader.ReadString();

		return new SshSftpStatusMessage(
			id,
			Enum.IsDefined((SshSftpStatusCode)code) ? (SshSftpStatusCode)code : SshSftpStatusCode.Failure,
			message);
	}

	private static List<SshSftpEntry> ReadNames(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		uint count = reader.ReadUInt32();

		if (count > reader.Remaining / SHORTEST_NAME_ENTRY)
		{
			throw Bad("A packet cannot hold as many names as it says.");
		}

		List<SshSftpEntry> entries = new((int)count);

		for (uint i = 0; i < count; i++)
		{
			ReadOnlyMemory<byte> name = ReadBytes(ref reader, packet);

			// The long name is for a listing that is shown; it is not read for anything.
			_ = reader.ReadString();
			SshSftpAttributes attributes = SshSftpVersion3Attributes.Read(ref reader, packet);

			// A server can hold names that are not UTF-8. One of them must not take the others with it, nor pass for
			// another name: it is read with replacement characters and flagged, with its bytes beside it.
			if (!Utf8.IsValid(name.Span))
			{
				attributes = attributes with
				{
					UntranslatedName = name,
					AttributeBits = SshSftpAttributeBits.TranslationError,
					ValidAttributeBits = SshSftpAttributeBits.TranslationError,
				};
			}

			entries.Add(new SshSftpEntry(Encoding.UTF8.GetString(name.Span), attributes));
		}

		return entries;
	}

	private static void WriteVersion3(IBufferWriter<byte> packet, SshSftpIdentifiedMessage message)
	{
		SshDataWriter writer = new(packet);

		switch (message)
		{
			case SshSftpOpenMessage open:
				Begin(ref writer, SshSftpPacketTypes.OPEN, open);
				SshSftpText.Write(ref writer, open.Path);
				writer.WriteUInt32(OpenFlags(open.Request));
				SshSftpVersion3Attributes.Write(ref writer, open.Request.Attributes, asked: true);
				break;

			case SshSftpHandleMessage { Type: SshSftpPacketTypes.CLOSE or SshSftpPacketTypes.FSTAT or SshSftpPacketTypes.READDIR } held:
				Begin(ref writer, held.Type, held);
				writer.WriteString(held.Handle.Span);
				break;

			case SshSftpPathMessage named when IsPathType(named.Type):
				Begin(ref writer, named.Type, named);
				SshSftpText.Write(ref writer, named.Path);
				break;

			case SshSftpPathAttributesMessage { Type: SshSftpPacketTypes.SETSTAT or SshSftpPacketTypes.MKDIR } set:
				Begin(ref writer, set.Type, set);
				SshSftpText.Write(ref writer, set.Path);
				SshSftpVersion3Attributes.Write(ref writer, set.Attributes, asked: true);
				break;

			case SshSftpHandleAttributesMessage set:
				Begin(ref writer, SshSftpPacketTypes.FSETSTAT, set);
				writer.WriteString(set.Handle.Span);
				SshSftpVersion3Attributes.Write(ref writer, set.Attributes, asked: true);
				break;

			case SshSftpReadMessage read:
				Begin(ref writer, SshSftpPacketTypes.READ, read);
				writer.WriteString(read.Handle.Span);
				writer.WriteUInt64(read.Offset);
				writer.WriteUInt32(read.Length);
				break;

			case SshSftpWriteMessage write:
				Begin(ref writer, SshSftpPacketTypes.WRITE, write);
				writer.WriteString(write.Handle.Span);
				writer.WriteUInt64(write.Offset);
				writer.WriteString(write.Data.Span);
				break;

			case SshSftpRenameMessage rename:
				if (rename.Options != SshSftpRenameOptions.None)
				{
					throw Unsupported("Version 3 has no options for a rename.");
				}

				Begin(ref writer, SshSftpPacketTypes.RENAME, rename);
				SshSftpText.Write(ref writer, rename.OldPath);
				SshSftpText.Write(ref writer, rename.NewPath);
				break;

			case SshSftpLinkMessage link:
				if (!link.Symbolic)
				{
					throw Unsupported("Version 3 makes symbolic links only.");
				}

				Begin(ref writer, SshSftpPacketTypes.SYMLINK, link);
				SshSftpText.Write(ref writer, link.LinkPath);
				SshSftpText.Write(ref writer, link.TargetPath);
				break;

			case SshSftpExtendedMessage extended:
				Begin(ref writer, SshSftpPacketTypes.EXTENDED, extended);
				SshSftpText.Write(ref writer, extended.Name);
				packet.Write(extended.Data.Span);
				break;

			case SshSftpLockMessage:
				throw Unsupported("Version 3 has no locks.");

			default:
				WriteVersion3Reply(packet, message);
				break;
		}
	}

	private static void WriteVersion3Reply(IBufferWriter<byte> packet, SshSftpIdentifiedMessage message)
	{
		SshDataWriter writer = new(packet);

		switch (message)
		{
			case SshSftpStatusMessage status:
				Begin(ref writer, SshSftpPacketTypes.STATUS, status);

				// Version 3 ends its codes at the one for an operation that is not supported.
				writer.WriteUInt32((uint)(status.Code <= SshSftpStatusCode.OperationUnsupported ? status.Code : SshSftpStatusCode.Failure));
				SshSftpText.Write(ref writer, status.Message);
				writer.WriteString(string.Empty);
				break;

			case SshSftpHandleReplyMessage held:
				if (held.Handle.Length > MAXIMUM_HANDLE_LENGTH)
				{
					throw new ArgumentException("A handle is at most 256 bytes long.", nameof(message));
				}

				Begin(ref writer, SshSftpPacketTypes.HANDLE, held);
				writer.WriteString(held.Handle.Span);
				break;

			case SshSftpDataMessage data:
				Begin(ref writer, SshSftpPacketTypes.DATA, data);
				writer.WriteString(data.Data.Span);
				break;

			case SshSftpNameMessage names:
				Begin(ref writer, SshSftpPacketTypes.NAME, names);
				writer.WriteUInt32((uint)names.Entries.Count);

				foreach (SshSftpEntry entry in names.Entries)
				{
					// The long name only has to fit in a listing, which the name does.
					SshSftpText.Write(ref writer, entry.Name);
					SshSftpText.Write(ref writer, entry.Name);
					SshSftpVersion3Attributes.Write(ref writer, entry.Attributes, asked: false);
				}

				break;

			case SshSftpAttributesMessage attributes:
				Begin(ref writer, SshSftpPacketTypes.ATTRS, attributes);
				SshSftpVersion3Attributes.Write(ref writer, attributes.Attributes, asked: false);
				break;

			case SshSftpExtendedReplyMessage extended:
				Begin(ref writer, SshSftpPacketTypes.EXTENDED_REPLY, extended);
				packet.Write(extended.Data.Span);
				break;

			default:
				throw new ArgumentException("The message names a packet type it is not for.", nameof(message));
		}
	}

	private static void Begin(ref SshDataWriter writer, byte type, SshSftpIdentifiedMessage message)
	{
		writer.WriteByte(type);
		writer.WriteUInt32(message.RequestId);
	}
}
