// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>
/// Turns SFTP messages into the packets of one protocol version and back.
/// </summary>
/// <remarks>
/// <para>
/// A packet here is its type and fields, without the length, which <see cref="SshSftpPacketTransport"/> handles. The layouts
/// of versions 3 to 6 differ, so every call names the version. <c>INIT</c> and <c>VERSION</c> read the same in all of
/// them. No packet type, field, flag or status code of another version than the one named is written or accepted.
/// </para>
/// <para>
/// A packet comes from a peer that is not trusted: every length and count is compared with what the packet holds before
/// anything of that size is made.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 3; draft-ietf-secsh-filexfer-04 section 3;
/// draft-ietf-secsh-filexfer-05 section 3; draft-ietf-secsh-filexfer-13 section 4.
/// </para>
/// </remarks>
public static partial class SshSftpCodec
{
	// Gap SFT-G1.
	private const int LOWEST_VERSION = 3;
	private const int HIGHEST_VERSION = 6;

	/// <summary>Writes a message as a packet.</summary>
	/// <param name="message">The message.</param>
	/// <param name="version">The version in use, from 3 to 6.</param>
	/// <returns>The type and fields of the packet.</returns>
	/// <remarks>
	/// What a request asks and the version cannot carry fails. A reply leaves out the attributes its version has no field
	/// for, and a status code that the version does not define is sent as <see cref="SshSftpStatusCode.Failure"/>.
	/// </remarks>
	/// <exception cref="ArgumentException">
	/// Thrown when the message names a packet type it is not for, a handle of a reply is longer than 256 bytes or a text
	/// cannot be written as UTF-8.
	/// </exception>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.OperationUnsupported"/> when the version has no way to say it.
	/// </exception>
	public static ReadOnlyMemory<byte> Encode(SshSftpMessage message, int version)
	{
		ArgumentNullException.ThrowIfNull(message);
		ArgumentOutOfRangeException.ThrowIfLessThan(version, LOWEST_VERSION);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(version, HIGHEST_VERSION);
		ArrayBufferWriter<byte> packet = new();
		SshDataWriter writer = new(packet);

		switch (message)
		{
			case SshSftpInitMessage init:
				WriteOpening(ref writer, SshSftpPacketTypes.INIT, init.Version, init.Extensions);
				break;

			case SshSftpVersionMessage answer:
				WriteOpening(ref writer, SshSftpPacketTypes.VERSION, answer.Version, answer.Extensions);
				break;

			case SshSftpIdentifiedMessage identified:
				WriteRequest(packet, identified, version);
				break;

			default:
				throw new ArgumentException("The message is none of the protocol.", nameof(message));
		}

		return packet.WrittenMemory;
	}

	/// <summary>Reads a packet. Data after the last field of a known packet is ignored from version 6.</summary>
	/// <remarks>
	/// A file name of a <c>NAME</c> reply that is not UTF-8 is read with replacement characters. Its entry then has
	/// <see cref="SshSftpAttributeBits.TranslationError"/> set and its bytes in
	/// <see cref="SshSftpAttributes.UntranslatedName"/>.
	/// </remarks>
	/// <param name="packet">The type and fields of the packet.</param>
	/// <param name="version">The version in use, from 3 to 6.</param>
	/// <returns>The message, whose memory can be that of <paramref name="packet"/>.</returns>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.BadMessage"/> when the packet is not well formed, a path or an extension
	/// name is not UTF-8 or a flag is not one of the version, and with
	/// <see cref="SshSftpStatusCode.OperationUnsupported"/> for a packet type the version does not have.
	/// </exception>
	public static SshSftpMessage Decode(ReadOnlyMemory<byte> packet, int version)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(version, LOWEST_VERSION);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(version, HIGHEST_VERSION);

		try
		{
			SshDataReader reader = new(packet.Span);
			byte type = reader.ReadByte();
			SshSftpMessage message = type switch
			{
				SshSftpPacketTypes.INIT => new SshSftpInitMessage(ReadVersion(ref reader), ReadExtensions(ref reader, packet)),
				SshSftpPacketTypes.VERSION => new SshSftpVersionMessage(ReadVersion(ref reader), ReadExtensions(ref reader, packet)),
				_ => ReadIdentified(type, ref reader, packet, version),
			};

			return reader.Remaining == 0 || version == HIGHEST_VERSION
				? message
				: throw Bad("A packet holds more than its fields.");
		}
		catch (SshException exception) when (exception is not SshSftpException)
		{
			throw new SshSftpException("A packet is not well formed.", exception) { Status = SshSftpStatusCode.BadMessage };
		}
	}

	internal static SshSftpException Bad(string message) => new(message) { Status = SshSftpStatusCode.BadMessage };

	internal static SshSftpException Unsupported(string message) => new(message) { Status = SshSftpStatusCode.OperationUnsupported };

	// The packet types each version has. SYMLINK ends with version 5, where LINK and the locks begin with version 6.
	private static bool IsOfVersion(byte type, int version) => type switch
	{
		>= SshSftpPacketTypes.OPEN and <= SshSftpPacketTypes.READLINK => true,
		SshSftpPacketTypes.SYMLINK => version < HIGHEST_VERSION,
		>= SshSftpPacketTypes.LINK and <= SshSftpPacketTypes.UNBLOCK => version == HIGHEST_VERSION,
		>= SshSftpPacketTypes.STATUS and <= SshSftpPacketTypes.ATTRS => true,
		SshSftpPacketTypes.EXTENDED or SshSftpPacketTypes.EXTENDED_REPLY => true,
		_ => false,
	};

	// The last status code each version defines.
	private static SshSftpStatusCode LastStatus(int version) => version switch
	{
		3 => SshSftpStatusCode.OperationUnsupported,
		4 => SshSftpStatusCode.NoMedia,
		5 => SshSftpStatusCode.LockConflict,
		_ => SshSftpStatusCode.NoMatchingByteRangeLock,
	};

	private static bool IsPathType(byte type) => type is SshSftpPacketTypes.LSTAT or SshSftpPacketTypes.STAT or SshSftpPacketTypes.OPENDIR
		or SshSftpPacketTypes.REMOVE or SshSftpPacketTypes.RMDIR or SshSftpPacketTypes.REALPATH or SshSftpPacketTypes.READLINK;

	private static void WriteOpening(ref SshDataWriter writer, byte type, int version, IReadOnlyList<SshSftpExtension> extensions)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(version);
		writer.WriteByte(type);
		writer.WriteUInt32((uint)version);

		foreach (SshSftpExtension extension in extensions)
		{
			SshSftpText.Write(ref writer, extension.Name);
			writer.WriteString(extension.Data.Span);
		}
	}

	// A peer may offer any number; the lower of both versions is used, so a huge one is as good as the largest.
	private static int ReadVersion(ref SshDataReader reader) => (int)Math.Min(reader.ReadUInt32(), int.MaxValue);

	private static List<SshSftpExtension> ReadExtensions(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		List<SshSftpExtension> extensions = [];

		while (reader.Remaining > 0)
		{
			string name = reader.ReadText();
			extensions.Add(new SshSftpExtension(name, ReadBytes(ref reader, packet)));
		}

		return extensions;
	}

	// A string as a part of the packet, not a copy of it.
	internal static ReadOnlyMemory<byte> ReadBytes(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		int length = reader.ReadString().Length;

		return packet.Slice(packet.Length - reader.Remaining - length, length);
	}

	// What is left of the packet belongs to the last field; nothing remains to be read after it.
	private static ReadOnlyMemory<byte> ReadRest(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		ReadOnlyMemory<byte> rest = packet[(packet.Length - reader.Remaining)..];
		reader = default;

		return rest;
	}
}
