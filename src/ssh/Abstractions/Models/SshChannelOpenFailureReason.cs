// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// The reason code with which a channel open is refused.
/// </summary>
/// <remarks>
/// <para>
/// A value received from a peer may be one that has no member here. Codes from 0xFE000000 to 0xFEFFFFFF are local
/// reasons for local channel types, and codes from 0xFF000000 up are experimental. Zero is not a code.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.1.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1008:Enums should have zero value", Justification = "Zero is not a reason code, so a member for it could be sent by mistake.")]
[SuppressMessage("Design", "CA1028:Enum storage should be Int32", Justification = "The code is a uint32 on the wire and private codes do not fit Int32.")]
public enum SshChannelOpenFailureReason : uint
{
	/// <summary>SSH_OPEN_ADMINISTRATIVELY_PROHIBITED.</summary>
	AdministrativelyProhibited = 1,

	/// <summary>SSH_OPEN_CONNECT_FAILED.</summary>
	ConnectFailed = 2,

	/// <summary>SSH_OPEN_UNKNOWN_CHANNEL_TYPE.</summary>
	UnknownChannelType = 3,

	/// <summary>SSH_OPEN_RESOURCE_SHORTAGE.</summary>
	ResourceShortage = 4,
}
