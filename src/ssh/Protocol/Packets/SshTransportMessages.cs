// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>
/// The payloads of the transport messages that are no part of the key exchange.
/// </summary>
/// <remarks>
/// <para>
/// Each method returns a whole payload, message number included.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 7.3, 10 and 11; RFC 8308 section 3.2.
/// </para>
/// </remarks>
public static class SshTransportMessages
{
	/// <summary>Builds SSH_MSG_DISCONNECT.</summary>
	/// <param name="reason">The reason. The reserved code 4 is refused.</param>
	/// <param name="description">The description.</param>
	/// <param name="languageTag">The language of the description.</param>
	/// <returns>The payload.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="reason"/> is reserved.</exception>
	public static byte[] Disconnect(SshDisconnectReason reason, string description = "", string languageTag = "")
	{
		// The codes of the specification, without the reserved 4, and the private use range.
		if ((uint)reason is 0 or 4 or (> 15 and < 0xFE000000))
		{
			throw new ArgumentOutOfRangeException(nameof(reason), reason, "The reason code is reserved.");
		}

		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = Start(output, SshMessageNumbers.DISCONNECT);
		writer.WriteUInt32((uint)reason);
		writer.WriteString(description);
		writer.WriteString(languageTag);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads SSH_MSG_DISCONNECT that a peer sent. Any reason code is accepted.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The disconnect, marked as sent by the peer.</returns>
	/// <exception cref="SshException">Thrown when the payload is another message or ends too early.</exception>
	public static SshDisconnect ParseDisconnect(ReadOnlySpan<byte> payload)
	{
		SshDataReader reader = Open(payload, SshMessageNumbers.DISCONNECT);
		SshDisconnectReason reason = (SshDisconnectReason)reader.ReadUInt32();

		// The text is for people; bytes that are not UTF-8 are replaced and do not hide the reason.
		string description = Encoding.UTF8.GetString(reader.ReadString());
		string languageTag = Encoding.UTF8.GetString(reader.ReadString());

		return new SshDisconnect { Reason = reason, Description = description, LanguageTag = languageTag, SentByPeer = true };
	}

	/// <summary>Builds SSH_MSG_IGNORE.</summary>
	/// <param name="data">The data the peer drops.</param>
	/// <returns>The payload.</returns>
	public static byte[] Ignore(ReadOnlySpan<byte> data)
	{
		ArrayBufferWriter<byte> output = new();
		Start(output, SshMessageNumbers.IGNORE).WriteString(data);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Builds SSH_MSG_UNIMPLEMENTED.</summary>
	/// <param name="sequenceNumber">The sequence number of the message that is not implemented.</param>
	/// <returns>The payload.</returns>
	public static byte[] Unimplemented(uint sequenceNumber)
	{
		ArrayBufferWriter<byte> output = new();
		Start(output, SshMessageNumbers.UNIMPLEMENTED).WriteUInt32(sequenceNumber);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Builds SSH_MSG_DEBUG.</summary>
	/// <param name="alwaysDisplay">Whether the peer should show the message without being asked.</param>
	/// <param name="message">The text.</param>
	/// <param name="languageTag">The language of the text.</param>
	/// <returns>The payload.</returns>
	public static byte[] Debug(bool alwaysDisplay, string message, string languageTag = "")
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = Start(output, SshMessageNumbers.DEBUG);
		writer.WriteBoolean(alwaysDisplay);
		writer.WriteString(message);
		writer.WriteString(languageTag);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Builds SSH_MSG_SERVICE_REQUEST.</summary>
	/// <param name="serviceName">The service.</param>
	/// <returns>The payload.</returns>
	public static byte[] ServiceRequest(string serviceName) => Service(SshMessageNumbers.SERVICE_REQUEST, serviceName);

	/// <summary>Builds SSH_MSG_SERVICE_ACCEPT.</summary>
	/// <param name="serviceName">The service.</param>
	/// <returns>The payload.</returns>
	public static byte[] ServiceAccept(string serviceName) => Service(SshMessageNumbers.SERVICE_ACCEPT, serviceName);

	/// <summary>Reads SSH_MSG_SERVICE_REQUEST that a peer sent.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The service.</returns>
	/// <exception cref="SshException">Thrown when the payload is another message or is not well formed.</exception>
	public static string ParseServiceRequest(ReadOnlySpan<byte> payload) => ParseService(payload, SshMessageNumbers.SERVICE_REQUEST);

	/// <summary>Reads SSH_MSG_SERVICE_ACCEPT that a peer sent.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The service.</returns>
	/// <exception cref="SshException">Thrown when the payload is another message or is not well formed.</exception>
	public static string ParseServiceAccept(ReadOnlySpan<byte> payload) => ParseService(payload, SshMessageNumbers.SERVICE_ACCEPT);

	/// <summary>Builds SSH_MSG_NEWKEYS.</summary>
	/// <returns>The payload.</returns>
	public static byte[] NewKeys() => [SshMessageNumbers.NEWKEYS];

	/// <summary>Builds SSH_MSG_NEWCOMPRESS.</summary>
	/// <returns>The payload.</returns>
	public static byte[] NewCompress() => [SshMessageNumbers.NEWCOMPRESS];

	private static SshDataWriter Start(ArrayBufferWriter<byte> output, byte message)
	{
		SshDataWriter writer = new(output);
		writer.WriteByte(message);

		return writer;
	}

	private static SshDataReader Open(ReadOnlySpan<byte> payload, byte message)
	{
		SshDataReader reader = new(payload);

		return reader.ReadByte() == message
			? reader
			: throw new SshException($"Message {message} was expected.") { DisconnectReason = SshDisconnectReason.ProtocolError };
	}

	private static byte[] Service(byte message, string serviceName)
	{
		ArgumentException.ThrowIfNullOrEmpty(serviceName);
		ArrayBufferWriter<byte> output = new();
		Start(output, message).WriteString(serviceName);

		return output.WrittenSpan.ToArray();
	}

	private static string ParseService(ReadOnlySpan<byte> payload, byte message)
	{
		SshDataReader reader = Open(payload, message);
		string serviceName = reader.ReadName();

		return reader.Remaining == 0
			? serviceName
			: throw new SshException("A service message has bytes after its name.") { DisconnectReason = SshDisconnectReason.ProtocolError };
	}
}
