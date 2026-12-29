// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Sftp.Protocol;

// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7; draft-ietf-secsh-filexfer-04 sections 6 and 7;
// draft-ietf-secsh-filexfer-05 sections 6 and 7; draft-ietf-secsh-filexfer-13 sections 8 and 9.
public static partial class SshSftpCodec
{
	private const SshSftpRenameOptions RENAME_OPTIONS = SshSftpRenameOptions.Overwrite | SshSftpRenameOptions.Atomic | SshSftpRenameOptions.Native;

	private const SshSftpLockModes LOCK_MODES = SshSftpLockModes.Read | SshSftpLockModes.Write | SshSftpLockModes.Delete | SshSftpLockModes.Advisory;

	private static void WriteRequest(IBufferWriter<byte> packet, SshSftpIdentifiedMessage message, int version)
	{
		SshDataWriter writer = new(packet);

		switch (message)
		{
			case SshSftpOpenMessage open:
				Begin(ref writer, SshSftpPacketTypes.OPEN, open);
				SshSftpText.Write(ref writer, open.Path);
				WriteOpen(ref writer, open.Request, version);
				break;

			case SshSftpHandleMessage { Type: SshSftpPacketTypes.CLOSE or SshSftpPacketTypes.FSTAT or SshSftpPacketTypes.READDIR } held:
				Begin(ref writer, held.Type, held);
				writer.WriteString(held.Handle.Span);

				if (held.Type == SshSftpPacketTypes.FSTAT)
				{
					WriteWantedAttributes(ref writer, version);
				}

				break;

			case SshSftpPathMessage named when IsPathType(named.Type):
				WritePath(ref writer, named, version);
				break;

			case SshSftpPathAttributesMessage { Type: SshSftpPacketTypes.SETSTAT or SshSftpPacketTypes.MKDIR } set:
				Begin(ref writer, set.Type, set);
				SshSftpText.Write(ref writer, set.Path);
				WriteAttributes(
					ref writer,
					set.Attributes,
					version,
					asked: true,
					set.Type == SshSftpPacketTypes.MKDIR ? SshSftpFileType.Directory : SshSftpFileType.Unknown);
				break;

			case SshSftpHandleAttributesMessage set:
				Begin(ref writer, SshSftpPacketTypes.FSETSTAT, set);
				writer.WriteString(set.Handle.Span);
				WriteAttributes(ref writer, set.Attributes, version, asked: true, SshSftpFileType.Unknown);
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
				WriteRename(ref writer, rename, version);
				break;

			case SshSftpLinkMessage link:
				WriteLink(ref writer, link, version);
				break;

			case SshSftpLockMessage held:
				WriteLock(ref writer, held, version);
				break;

			case SshSftpExtendedMessage extended:
				Begin(ref writer, SshSftpPacketTypes.EXTENDED, extended);
				SshSftpText.Write(ref writer, extended.Name);
				packet.Write(extended.Data.Span);
				break;

			default:
				WriteReply(packet, message, version);
				break;
		}
	}

	private static void WriteReply(IBufferWriter<byte> packet, SshSftpIdentifiedMessage message, int version)
	{
		SshDataWriter writer = new(packet);

		switch (message)
		{
			case SshSftpStatusMessage status:
				WriteStatus(ref writer, status, version);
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
				WriteEndMark(ref writer, data.EndOfFile, version);
				break;

			case SshSftpNameMessage names:
				Begin(ref writer, SshSftpPacketTypes.NAME, names);
				writer.WriteUInt32((uint)names.Entries.Count);

				foreach (SshSftpEntry entry in names.Entries)
				{
					SshSftpText.Write(ref writer, entry.Name);

					// The long name only has to fit in a listing, which the name does.
					if (version == LOWEST_VERSION)
					{
						SshSftpText.Write(ref writer, entry.Name);
					}

					WriteAttributes(ref writer, entry.Attributes, version, asked: false, SshSftpFileType.Unknown);
				}

				WriteEndMark(ref writer, names.EndOfList, version);
				break;

			case SshSftpAttributesMessage attributes:
				Begin(ref writer, SshSftpPacketTypes.ATTRS, attributes);
				WriteAttributes(ref writer, attributes.Attributes, version, asked: false, SshSftpFileType.Unknown);
				break;

			case SshSftpExtendedReplyMessage extended:
				Begin(ref writer, SshSftpPacketTypes.EXTENDED_REPLY, extended);
				packet.Write(extended.Data.Span);
				break;

			default:
				throw new ArgumentException("The message names a packet type it is not for.", nameof(message));
		}
	}

	private static void WriteStatus(ref SshDataWriter writer, SshSftpStatusMessage status, int version)
	{
		SshSftpStatusCode code = status.Code <= LastStatus(version) ? status.Code : SshSftpStatusCode.Failure;
		Begin(ref writer, SshSftpPacketTypes.STATUS, status);
		writer.WriteUInt32((uint)code);
		SshSftpText.Write(ref writer, status.Message);
		writer.WriteString(string.Empty);

		if (version >= 5 && code == SshSftpStatusCode.UnknownPrincipal)
		{
			foreach (string name in status.UnknownPrincipals)
			{
				SshSftpText.Write(ref writer, name);
			}
		}
	}

	private static void Begin(ref SshDataWriter writer, byte type, SshSftpIdentifiedMessage message)
	{
		writer.WriteByte(type);
		writer.WriteUInt32(message.RequestId);
	}

	private static void WriteAttributes(ref SshDataWriter writer, SshSftpAttributes attributes, int version, bool asked, SshSftpFileType type)
	{
		if (version == LOWEST_VERSION)
		{
			SshSftpVersion3Attributes.Write(ref writer, attributes, asked);
		}
		else
		{
			SshSftpVersion4Attributes.Write(ref writer, attributes, version, asked, type);
		}
	}

	private static void WriteWantedAttributes(ref SshDataWriter writer, int version)
	{
		if (version > LOWEST_VERSION)
		{
			writer.WriteUInt32(SshSftpVersion4Attributes.Flags(version));
		}
	}

	private static void WritePath(ref SshDataWriter writer, SshSftpPathMessage request, int version)
	{
		bool composed = request.RealPathControl != 0 || request.ComposePaths.Count > 0;

		if (composed && (version < HIGHEST_VERSION || request.Type != SshSftpPacketTypes.REALPATH))
		{
			throw Unsupported("Only a REALPATH of version 6 says what to check and what to put together.");
		}

		Begin(ref writer, request.Type, request);
		SshSftpText.Write(ref writer, request.Path);

		if (request.Type is SshSftpPacketTypes.STAT or SshSftpPacketTypes.LSTAT)
		{
			WriteWantedAttributes(ref writer, version);
		}

		if (composed)
		{
			if (request.RealPathControl is < 1 or > 3)
			{
				throw new ArgumentException("Paths to put together follow a check from 1 to 3.", nameof(request));
			}

			writer.WriteByte(request.RealPathControl);

			foreach (string path in request.ComposePaths)
			{
				SshSftpText.Write(ref writer, path);
			}
		}
	}

	private static void WriteRename(ref SshDataWriter writer, SshSftpRenameMessage rename, int version)
	{
		if ((rename.Options & ~(version < 5 ? SshSftpRenameOptions.None : RENAME_OPTIONS)) != 0)
		{
			throw Unsupported($"Version {version} cannot rename on these terms.");
		}

		Begin(ref writer, SshSftpPacketTypes.RENAME, rename);
		SshSftpText.Write(ref writer, rename.OldPath);
		SshSftpText.Write(ref writer, rename.NewPath);

		if (version >= 5)
		{
			writer.WriteUInt32((uint)rename.Options);
		}
	}

	private static void WriteLink(ref SshDataWriter writer, SshSftpLinkMessage link, int version)
	{
		if (version < HIGHEST_VERSION && !link.Symbolic)
		{
			throw Unsupported($"Version {version} makes symbolic links only.");
		}

		Begin(ref writer, version < HIGHEST_VERSION ? SshSftpPacketTypes.SYMLINK : SshSftpPacketTypes.LINK, link);
		SshSftpText.Write(ref writer, link.LinkPath);
		SshSftpText.Write(ref writer, link.TargetPath);

		if (version == HIGHEST_VERSION)
		{
			writer.WriteBoolean(link.Symbolic);
		}
	}

	private static void WriteLock(ref SshDataWriter writer, SshSftpLockMessage held, int version)
	{
		if (version < HIGHEST_VERSION)
		{
			throw Unsupported($"Version {version} has no locks.");
		}

		if ((held.Modes & ~LOCK_MODES) != 0)
		{
			throw new ArgumentException("A lock has no such mode.", nameof(held));
		}

		Begin(ref writer, held.Modes == SshSftpLockModes.None ? SshSftpPacketTypes.UNBLOCK : SshSftpPacketTypes.BLOCK, held);
		writer.WriteString(held.Handle.Span);
		writer.WriteUInt64(held.Offset);
		writer.WriteUInt64(held.Length);

		if (held.Modes != SshSftpLockModes.None)
		{
			writer.WriteUInt32((uint)held.Modes);
		}
	}

	private static void WriteEndMark(ref SshDataWriter writer, bool end, int version)
	{
		if (end && version == HIGHEST_VERSION)
		{
			writer.WriteBoolean(true);
		}
	}
}
