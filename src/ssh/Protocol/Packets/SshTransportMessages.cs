// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	public static byte[] Disconnect(SshDisconnectReason reason, string description = "", string languageTag = "") => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_DISCONNECT that a peer sent. Any reason code is accepted.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The disconnect, marked as sent by the peer.</returns>
	/// <exception cref="SshException">Thrown when the payload is another message or ends too early.</exception>
	public static SshDisconnect ParseDisconnect(ReadOnlySpan<byte> payload) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_IGNORE.</summary>
	/// <param name="data">The data the peer drops.</param>
	/// <returns>The payload.</returns>
	public static byte[] Ignore(ReadOnlySpan<byte> data) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_UNIMPLEMENTED.</summary>
	/// <param name="sequenceNumber">The sequence number of the message that is not implemented.</param>
	/// <returns>The payload.</returns>
	public static byte[] Unimplemented(uint sequenceNumber) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_DEBUG.</summary>
	/// <param name="alwaysDisplay">Whether the peer should show the message without being asked.</param>
	/// <param name="message">The text.</param>
	/// <param name="languageTag">The language of the text.</param>
	/// <returns>The payload.</returns>
	public static byte[] Debug(bool alwaysDisplay, string message, string languageTag = "") => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_SERVICE_REQUEST.</summary>
	/// <param name="serviceName">The service.</param>
	/// <returns>The payload.</returns>
	public static byte[] ServiceRequest(string serviceName) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_SERVICE_ACCEPT.</summary>
	/// <param name="serviceName">The service.</param>
	/// <returns>The payload.</returns>
	public static byte[] ServiceAccept(string serviceName) => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_SERVICE_REQUEST that a peer sent.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The service.</returns>
	/// <exception cref="SshException">Thrown when the payload is another message or is not well formed.</exception>
	public static string ParseServiceRequest(ReadOnlySpan<byte> payload) => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_SERVICE_ACCEPT that a peer sent.</summary>
	/// <param name="payload">The payload.</param>
	/// <returns>The service.</returns>
	/// <exception cref="SshException">Thrown when the payload is another message or is not well formed.</exception>
	public static string ParseServiceAccept(ReadOnlySpan<byte> payload) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_NEWKEYS.</summary>
	/// <returns>The payload.</returns>
	public static byte[] NewKeys() => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_NEWCOMPRESS.</summary>
	/// <returns>The payload.</returns>
	public static byte[] NewCompress() => throw new NotImplementedException();
}
