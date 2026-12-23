// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The numbers of the SSH agent protocol.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 5, 5.2.7, 5.6.1, 9.1, 9.2 and 9.3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class SshAgentMessages
{
	public const byte FAILURE = 5;
	public const byte SUCCESS = 6;
	public const byte REQUEST_IDENTITIES = 11;
	public const byte IDENTITIES_ANSWER = 12;
	public const byte SIGN_REQUEST = 13;
	public const byte SIGN_RESPONSE = 14;
	public const byte ADD_IDENTITY = 17;
	public const byte REMOVE_IDENTITY = 18;
	public const byte REMOVE_ALL_IDENTITIES = 19;
	public const byte ADD_SMARTCARD_KEY = 20;
	public const byte REMOVE_SMARTCARD_KEY = 21;
	public const byte LOCK = 22;
	public const byte UNLOCK = 23;
	public const byte ADD_ID_CONSTRAINED = 25;
	public const byte ADD_SMARTCARD_KEY_CONSTRAINED = 26;
	public const byte EXTENSION = 27;
	public const byte EXTENSION_FAILURE = 28;
	public const byte EXTENSION_RESPONSE = 29;

	public const byte CONSTRAIN_LIFETIME = 1;
	public const byte CONSTRAIN_CONFIRM = 2;

	public const uint RSA_SHA2_256_FLAG = 0x02;
	public const uint RSA_SHA2_512_FLAG = 0x04;

	/// <summary>The extension that lists the extensions an agent has.</summary>
	public const string QUERY = "query";
}
