// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Models;

/// <summary>
/// Message numbers of the SSH protocol, the first byte of a packet payload.
/// </summary>
/// <remarks>
/// <para>
/// The numbers of the two method ranges are reused between key exchange methods and between authentication methods, so
/// each method defines its own constants inside its range.
/// </para>
/// <para>
/// Specification: RFC 4251 section 7; RFC 4252 section 5; RFC 4253 section 12; RFC 4254 section 9; RFC 8308 section 4.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshMessageNumbers
{
	/// <summary>SSH_MSG_DISCONNECT.</summary>
	public const byte DISCONNECT = 1;

	/// <summary>SSH_MSG_IGNORE.</summary>
	public const byte IGNORE = 2;

	/// <summary>SSH_MSG_UNIMPLEMENTED.</summary>
	public const byte UNIMPLEMENTED = 3;

	/// <summary>SSH_MSG_DEBUG.</summary>
	public const byte DEBUG = 4;

	/// <summary>SSH_MSG_SERVICE_REQUEST.</summary>
	public const byte SERVICE_REQUEST = 5;

	/// <summary>SSH_MSG_SERVICE_ACCEPT.</summary>
	public const byte SERVICE_ACCEPT = 6;

	/// <summary>SSH_MSG_EXT_INFO.</summary>
	public const byte EXT_INFO = 7;

	/// <summary>SSH_MSG_NEWCOMPRESS.</summary>
	public const byte NEWCOMPRESS = 8;

	/// <summary>SSH_MSG_KEXINIT.</summary>
	public const byte KEXINIT = 20;

	/// <summary>SSH_MSG_NEWKEYS.</summary>
	public const byte NEWKEYS = 21;

	/// <summary>The lowest number a key exchange method may use.</summary>
	public const byte KEY_EXCHANGE_METHOD_FIRST = 30;

	/// <summary>The highest number a key exchange method may use.</summary>
	public const byte KEY_EXCHANGE_METHOD_LAST = 49;

	/// <summary>SSH_MSG_USERAUTH_REQUEST.</summary>
	public const byte USERAUTH_REQUEST = 50;

	/// <summary>SSH_MSG_USERAUTH_FAILURE.</summary>
	public const byte USERAUTH_FAILURE = 51;

	/// <summary>SSH_MSG_USERAUTH_SUCCESS.</summary>
	public const byte USERAUTH_SUCCESS = 52;

	/// <summary>SSH_MSG_USERAUTH_BANNER.</summary>
	public const byte USERAUTH_BANNER = 53;

	/// <summary>The lowest number an authentication method may use.</summary>
	public const byte AUTHENTICATION_METHOD_FIRST = 60;

	/// <summary>The highest number an authentication method may use.</summary>
	public const byte AUTHENTICATION_METHOD_LAST = 79;

	/// <summary>SSH_MSG_GLOBAL_REQUEST.</summary>
	public const byte GLOBAL_REQUEST = 80;

	/// <summary>SSH_MSG_REQUEST_SUCCESS.</summary>
	public const byte REQUEST_SUCCESS = 81;

	/// <summary>SSH_MSG_REQUEST_FAILURE.</summary>
	public const byte REQUEST_FAILURE = 82;

	/// <summary>SSH_MSG_CHANNEL_OPEN.</summary>
	public const byte CHANNEL_OPEN = 90;

	/// <summary>SSH_MSG_CHANNEL_OPEN_CONFIRMATION.</summary>
	public const byte CHANNEL_OPEN_CONFIRMATION = 91;

	/// <summary>SSH_MSG_CHANNEL_OPEN_FAILURE.</summary>
	public const byte CHANNEL_OPEN_FAILURE = 92;

	/// <summary>SSH_MSG_CHANNEL_WINDOW_ADJUST.</summary>
	public const byte CHANNEL_WINDOW_ADJUST = 93;

	/// <summary>SSH_MSG_CHANNEL_DATA.</summary>
	public const byte CHANNEL_DATA = 94;

	/// <summary>SSH_MSG_CHANNEL_EXTENDED_DATA.</summary>
	public const byte CHANNEL_EXTENDED_DATA = 95;

	/// <summary>SSH_MSG_CHANNEL_EOF.</summary>
	public const byte CHANNEL_EOF = 96;

	/// <summary>SSH_MSG_CHANNEL_CLOSE.</summary>
	public const byte CHANNEL_CLOSE = 97;

	/// <summary>SSH_MSG_CHANNEL_REQUEST.</summary>
	public const byte CHANNEL_REQUEST = 98;

	/// <summary>SSH_MSG_CHANNEL_SUCCESS.</summary>
	public const byte CHANNEL_SUCCESS = 99;

	/// <summary>SSH_MSG_CHANNEL_FAILURE.</summary>
	public const byte CHANNEL_FAILURE = 100;
}
