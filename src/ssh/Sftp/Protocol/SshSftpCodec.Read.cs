// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Unicode;

namespace GoldBull.Ssh.Sftp.Protocol;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7; draft-ietf-secsh-filexfer-04 sections 6 and 7;
// draft-ietf-secsh-filexfer-05 sections 6 and 7; draft-ietf-secsh-filexfer-13 sections 8 and 9.
public static partial class SshSftpCodec
{
	private const int MAXIMUM_HANDLE_LENGTH = 256;

	private static SshSftpIdentifiedMessage ReadIdentified(byte type, ref SshDataReader reader, ReadOnlyMemory<byte> packet, int version)
	{
		if (!IsOfVersion(type, version))
		{
			throw Unsupported($"Version {version} has no packet type {type}.");
		}

		uint id = reader.ReadUInt32();

		switch (type)
		{
			case SshSftpPacketTypes.OPEN:
				string path = reader.ReadText();

				return new SshSftpOpenMessage(id, path, ReadOpen(ref reader, packet, version));

			case SshSftpPacketTypes.CLOSE or SshSftpPacketTypes.READDIR:
				return new SshSftpHandleMessage(id, type, ReadBytes(ref reader, packet));

			case SshSftpPacketTypes.FSTAT:
				SshSftpHandleMessage describe = new(id, type, ReadBytes(ref reader, packet));
				SkipWantedAttributes(ref reader, version);

				return describe;

			case SshSftpPacketTypes.LSTAT or SshSftpPacketTypes.STAT:
				SshSftpPathMessage status = new(id, type, reader.ReadText());
				SkipWantedAttributes(ref reader, version);

				return status;

			case SshSftpPacketTypes.READ:
				return new SshSftpReadMessage(id, ReadBytes(ref reader, packet), reader.ReadUInt64(), reader.ReadUInt32());

			case SshSftpPacketTypes.WRITE:
				return new SshSftpWriteMessage(id, ReadBytes(ref reader, packet), reader.ReadUInt64(), ReadBytes(ref reader, packet));

			case SshSftpPacketTypes.SETSTAT or SshSftpPacketTypes.MKDIR:
				return new SshSftpPathAttributesMessage(id, type, reader.ReadText(), ReadAttributes(ref reader, packet, version));

			case SshSftpPacketTypes.FSETSTAT:
				return new SshSftpHandleAttributesMessage(id, ReadBytes(ref reader, packet), ReadAttributes(ref reader, packet, version));

			case SshSftpPacketTypes.RENAME:
				return new SshSftpRenameMessage(id, reader.ReadText(), reader.ReadText(), ReadRenameOptions(ref reader, version));

			case SshSftpPacketTypes.SYMLINK:
				return new SshSftpLinkMessage(id, reader.ReadText(), reader.ReadText(), Symbolic: true);

			case SshSftpPacketTypes.LINK:
				return new SshSftpLinkMessage(id, reader.ReadText(), reader.ReadText(), reader.ReadBoolean());

			case SshSftpPacketTypes.BLOCK:
				return new SshSftpLockMessage(id, ReadBytes(ref reader, packet), reader.ReadUInt64(), reader.ReadUInt64(), ReadLockModes(ref reader));

			case SshSftpPacketTypes.UNBLOCK:
				return new SshSftpLockMessage(id, ReadBytes(ref reader, packet), reader.ReadUInt64(), reader.ReadUInt64(), SshSftpLockModes.None);

			case SshSftpPacketTypes.REALPATH:
				return ReadRealPath(id, ref reader, version);

			case SshSftpPacketTypes.STATUS:
				return ReadStatus(id, ref reader, version);

			case SshSftpPacketTypes.HANDLE:
				ReadOnlyMemory<byte> handle = ReadBytes(ref reader, packet);

				return handle.Length <= MAXIMUM_HANDLE_LENGTH
					? new SshSftpHandleReplyMessage(id, handle)
					: throw Bad("A handle is longer than 256 bytes.");

			case SshSftpPacketTypes.DATA:
				return new SshSftpDataMessage(id, ReadBytes(ref reader, packet), EndOfFile: ReadEndMark(ref reader, version));

			case SshSftpPacketTypes.NAME:
				return new SshSftpNameMessage(id, ReadNames(ref reader, packet, version), EndOfList: ReadEndMark(ref reader, version));

			case SshSftpPacketTypes.ATTRS:
				return new SshSftpAttributesMessage(id, ReadAttributes(ref reader, packet, version));

			case SshSftpPacketTypes.EXTENDED:
				return new SshSftpExtendedMessage(id, reader.ReadText(), ReadRest(ref reader, packet));

			case SshSftpPacketTypes.EXTENDED_REPLY:
				return new SshSftpExtendedReplyMessage(id, ReadRest(ref reader, packet));

			// The requests that name a path and nothing else.
			default:
				return new SshSftpPathMessage(id, type, reader.ReadText());
		}
	}

	private static SshSftpAttributes ReadAttributes(ref SshDataReader reader, ReadOnlyMemory<byte> packet, int version) =>
		version == LOWEST_VERSION
			? SshSftpVersion3Attributes.Read(ref reader, packet)
			: SshSftpVersion4Attributes.Read(ref reader, packet, version);

	// From version 4 STAT, LSTAT and FSTAT say which attributes are wanted. It is a hint, and the reply says what it holds.
	private static void SkipWantedAttributes(ref SshDataReader reader, int version)
	{
		if (version > LOWEST_VERSION)
		{
			_ = reader.ReadUInt32();
		}
	}

	private static SshSftpRenameOptions ReadRenameOptions(ref SshDataReader reader, int version)
	{
		if (version < 5)
		{
			return SshSftpRenameOptions.None;
		}

		uint options = reader.ReadUInt32();

		return (options & ~(uint)RENAME_OPTIONS) == 0 ? (SshSftpRenameOptions)options : throw Bad("A rename flag is not one of the version.");
	}

	private static SshSftpLockModes ReadLockModes(ref SshDataReader reader)
	{
		uint modes = reader.ReadUInt32();

		// A lock that keeps nobody from anything would read as an UNBLOCK.
		return modes != 0 && (modes & ~(uint)LOCK_MODES) == 0 ? (SshSftpLockModes)modes : throw Bad("A lock mask names no lock or an unknown one.");
	}

	// The control byte and the paths to put together are both optional and only of version 6.
	private static SshSftpPathMessage ReadRealPath(uint id, ref SshDataReader reader, int version)
	{
		SshSftpPathMessage request = new(id, SshSftpPacketTypes.REALPATH, reader.ReadText());

		if (version < HIGHEST_VERSION || reader.Remaining == 0)
		{
			return request;
		}

		byte control = reader.ReadByte();

		if (control is < 1 or > 3)
		{
			throw Bad("A REALPATH asks for a check that there is none of.");
		}

		List<string> composed = [];

		while (reader.Remaining > 0)
		{
			composed.Add(reader.ReadText());
		}

		return request with { RealPathControl = control, ComposePaths = composed };
	}

	private static SshSftpStatusMessage ReadStatus(uint id, ref SshDataReader reader, int version)
	{
		uint code = reader.ReadUInt32();

		// Text for people: what of it is not UTF-8 is replaced, and does not lose the result.
		string message = SshSftpText.ReadForPeople(ref reader);
		_ = reader.ReadString();
		SshSftpStatusMessage status = new(
			id,
			code <= (uint)LastStatus(version) ? (SshSftpStatusCode)code : SshSftpStatusCode.Failure,
			message);

		// From version 5 data about the error can follow. Only that of an unknown principal has a form: their names.
		if (version < 5)
		{
			return status;
		}

		List<string> unknown = [];

		while (status.Code == SshSftpStatusCode.UnknownPrincipal && reader.Remaining > 0)
		{
			unknown.Add(SshSftpText.ReadForPeople(ref reader));
		}

		reader = default;

		return status with { UnknownPrincipals = unknown };
	}

	// Version 6 can end DATA and NAME with a flag that there is no more.
	private static bool ReadEndMark(ref SshDataReader reader, int version) =>
		version == HIGHEST_VERSION && reader.Remaining > 0 && reader.ReadBoolean();

	private static List<SshSftpEntry> ReadNames(ref SshDataReader reader, ReadOnlyMemory<byte> packet, int version)
	{
		uint count = reader.ReadUInt32();

		// The least an entry takes: in version 3 the two names and the flags of the attributes, later the name, the flags
		// and the type.
		int shortest = version == LOWEST_VERSION ? 3 * sizeof(uint) : (2 * sizeof(uint)) + sizeof(byte);

		if (count > reader.Remaining / shortest)
		{
			throw Bad("A packet cannot hold as many names as it says.");
		}

		List<SshSftpEntry> entries = new((int)count);

		for (uint i = 0; i < count; i++)
		{
			ReadOnlyMemory<byte> name = ReadBytes(ref reader, packet);

			// The long name of version 3 is for a listing that is shown; it is not read for anything.
			if (version == LOWEST_VERSION)
			{
				_ = reader.ReadString();
			}

			SshSftpAttributes attributes = ReadAttributes(ref reader, packet, version);

			// A server can hold names that are not UTF-8. One of them must not take the others with it, nor pass for
			// another name: it is read with replacement characters and flagged, with its bytes beside it.
			if (!Utf8.IsValid(name.Span))
			{
				attributes = attributes with
				{
					UntranslatedName = name,
					AttributeBits = (attributes.AttributeBits ?? SshSftpAttributeBits.None) | SshSftpAttributeBits.TranslationError,
					ValidAttributeBits = (attributes.ValidAttributeBits ?? SshSftpAttributeBits.None) | SshSftpAttributeBits.TranslationError,
				};
			}

			entries.Add(new SshSftpEntry(Encoding.UTF8.GetString(name.Span), attributes));
		}

		return entries;
	}
}
