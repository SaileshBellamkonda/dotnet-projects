// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The reason code of a disconnect message.
/// </summary>
/// <remarks>
/// <para>
/// A value received from a peer may be one that has no member here. Code 4 is reserved: it is never sent and has no
/// meaning when received. Codes from 0xFE000000 up are for private use. Zero is not a code.
/// </para>
/// <para>
/// Specification: RFC 4253 section 11.1.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Zero is not a reason code, so a member for it could be sent by mistake.")]
[SuppressMessage("Design", "CA1028:Enum storage should be Int32", Justification = "The code is a uint32 on the wire and private codes do not fit Int32.")]
public enum SshDisconnectReason : uint
{
	/// <summary>SSH_DISCONNECT_HOST_NOT_ALLOWED_TO_CONNECT.</summary>
	HostNotAllowedToConnect = 1,

	/// <summary>SSH_DISCONNECT_PROTOCOL_ERROR.</summary>
	ProtocolError = 2,

	/// <summary>SSH_DISCONNECT_KEY_EXCHANGE_FAILED.</summary>
	KeyExchangeFailed = 3,

	/// <summary>SSH_DISCONNECT_MAC_ERROR.</summary>
	MacError = 5,

	/// <summary>SSH_DISCONNECT_COMPRESSION_ERROR.</summary>
	CompressionError = 6,

	/// <summary>SSH_DISCONNECT_SERVICE_NOT_AVAILABLE.</summary>
	ServiceNotAvailable = 7,

	/// <summary>SSH_DISCONNECT_PROTOCOL_VERSION_NOT_SUPPORTED.</summary>
	ProtocolVersionNotSupported = 8,

	/// <summary>SSH_DISCONNECT_HOST_KEY_NOT_VERIFIABLE.</summary>
	HostKeyNotVerifiable = 9,

	/// <summary>SSH_DISCONNECT_CONNECTION_LOST.</summary>
	ConnectionLost = 10,

	/// <summary>SSH_DISCONNECT_BY_APPLICATION.</summary>
	ByApplication = 11,

	/// <summary>SSH_DISCONNECT_TOO_MANY_CONNECTIONS.</summary>
	TooManyConnections = 12,

	/// <summary>SSH_DISCONNECT_AUTH_CANCELLED_BY_USER.</summary>
	AuthCancelledByUser = 13,

	/// <summary>SSH_DISCONNECT_NO_MORE_AUTH_METHODS_AVAILABLE.</summary>
	NoMoreAuthMethodsAvailable = 14,

	/// <summary>SSH_DISCONNECT_ILLEGAL_USER_NAME.</summary>
	IllegalUserName = 15,
}
