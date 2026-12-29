// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>The messages a scripted peer sends, encoded from RFC 4254 and RFC 8308, not by the code under test.</summary>
internal static class ConnectionWire
{
	public static byte[] Open(string channelType, uint sender, uint window, uint maximumPacket) =>
		Message(SshMessageNumbers.CHANNEL_OPEN).WriteString(channelType).WriteUInt32(sender).WriteUInt32(window).WriteUInt32(maximumPacket).ToArray();

	public static byte[] Confirmation(uint recipient, uint sender, uint window, uint maximumPacket) =>
		Message(SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION).WriteUInt32(recipient).WriteUInt32(sender).WriteUInt32(window).WriteUInt32(maximumPacket).ToArray();

	public static byte[] WindowAdjust(uint recipient, uint count) =>
		Message(SshMessageNumbers.CHANNEL_WINDOW_ADJUST).WriteUInt32(recipient).WriteUInt32(count).ToArray();

	public static byte[] Data(uint recipient, ReadOnlySpan<byte> data) =>
		Message(SshMessageNumbers.CHANNEL_DATA).WriteUInt32(recipient).WriteString(data).ToArray();

	public static byte[] ExtendedData(uint recipient, uint dataType, ReadOnlySpan<byte> data) =>
		Message(SshMessageNumbers.CHANNEL_EXTENDED_DATA).WriteUInt32(recipient).WriteUInt32(dataType).WriteString(data).ToArray();

	public static byte[] OpenFailure(uint recipient) => Message(SshMessageNumbers.CHANNEL_OPEN_FAILURE)
		.WriteUInt32(recipient).WriteUInt32((uint)SshChannelOpenFailureReason.ConnectFailed).WriteString("no").WriteString(string.Empty).ToArray();

	public static byte[] Disconnect() =>
		Message(SshMessageNumbers.DISCONNECT).WriteUInt32((uint)SshDisconnectReason.ByApplication).WriteString("done").WriteString(string.Empty).ToArray();

	public static byte[] Eof(uint recipient) => Message(SshMessageNumbers.CHANNEL_EOF).WriteUInt32(recipient).ToArray();

	public static byte[] Close(uint recipient) => Message(SshMessageNumbers.CHANNEL_CLOSE).WriteUInt32(recipient).ToArray();

	public static byte[] Request(uint recipient, string name, bool wantReply, ReadOnlySpan<byte> data = default) =>
		Message(SshMessageNumbers.CHANNEL_REQUEST).WriteUInt32(recipient).WriteString(name).WriteBoolean(wantReply).WriteRaw(data).ToArray();

	public static byte[] ChannelSuccess(uint recipient) => Message(SshMessageNumbers.CHANNEL_SUCCESS).WriteUInt32(recipient).ToArray();

	public static byte[] GlobalRequest(string name, bool wantReply, ReadOnlySpan<byte> data = default) =>
		Message(SshMessageNumbers.GLOBAL_REQUEST).WriteString(name).WriteBoolean(wantReply).WriteRaw(data).ToArray();

	public static byte[] RequestSuccess(ReadOnlySpan<byte> data = default) => Message(SshMessageNumbers.REQUEST_SUCCESS).WriteRaw(data).ToArray();

	public static byte[] RequestFailure() => Message(SshMessageNumbers.REQUEST_FAILURE).ToArray();

	public static byte[] ExtensionInfo(string name, string value) =>
		Message(SshMessageNumbers.EXT_INFO).WriteUInt32(1).WriteString(name).WriteString(value).ToArray();

	/// <summary>The field of a request or of an open that holds one string.</summary>
	public static byte[] Text(string value) => new PeerDataWriter().WriteString(value).ToArray();

	private static PeerDataWriter Message(byte number) => new PeerDataWriter().WriteByte(number);
}
