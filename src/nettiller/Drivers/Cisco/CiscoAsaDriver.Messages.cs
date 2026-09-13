// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <content>The texts of the exceptions thrown when privileged mode is not reached. None quotes a credential, a prompt, or a line the firewall printed.</content>
internal sealed partial class CiscoAsaDriver
{
	/// <summary>The message for an enable secret that the firewall did not accept.</summary>
	private const string ENABLE_FAILURE_MESSAGE = "The enable secret was not accepted, so privileged mode was not reached.";

	/// <summary>The message for a login that did not reach privileged mode with the credentials of the session.</summary>
	private const string LOGIN_NOT_ACCEPTED_MESSAGE = "Privileged mode was not reached with the supplied credentials, and no further login attempt was made.";

	/// <summary>The message for a firewall that asks for a user name when the session has none.</summary>
	private const string MISSING_USER_NAME_MESSAGE = "The firewall asked for a user name and none is configured for this session, so no password was typed.";
}
