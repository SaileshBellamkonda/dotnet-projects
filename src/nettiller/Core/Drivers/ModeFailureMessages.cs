// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The fixed messages of the exceptions thrown when a change of mode did not happen.
/// </summary>
/// <remarks>
/// <para>
/// Each message is one constant text that says which transition failed and what the session verified afterwards. None holds the command that was sent, a prompt, a host name, a credential, a configuration line,
/// or any text the device printed: that detail belongs to the log of the session, and a mode failure is an operational fact. The messages of the three transitions that can be told apart in a log (leaving the
/// privileged mode, entering the configuration mode, leaving the configuration mode) differ.
/// </para>
/// <para>
/// A message that reports rejected credentials does not suggest another attempt, because repeating a wrong secret can lock an account.
/// </para>
/// </remarks>
internal static class ModeFailureMessages
{
	/// <summary>The message for a privileged mode that the device did not grant. It says that no further attempt was made.</summary>
	internal const string ENABLE_FAILURE_MESSAGE = "The device did not grant enable mode with the credentials supplied. No further attempt was made.";

	/// <summary>The message for a session that is still privileged after the command that leaves the privileged mode.</summary>
	internal const string EXIT_ENABLE_FAILED_MESSAGE = "The device still reported enable mode after the session asked to leave it.";

	/// <summary>The message for a session that is not in the configuration mode after the command that enters it.</summary>
	internal const string ENTER_CONFIG_FAILED_MESSAGE = "The device did not report configuration mode after the session asked to enter it.";

	/// <summary>The message for a session that is still in the configuration mode after the command that leaves it.</summary>
	internal const string EXIT_CONFIG_FAILED_MESSAGE = "The device still reported configuration mode after the session asked to leave it.";

	/// <summary>The message for lines left in a persistent candidate configuration that could not be discarded when the session entered the configuration mode.</summary>
	internal const string DISCARD_ON_ENTRY_FAILED_MESSAGE = "The candidate configuration still holds lines that could not be discarded, so configuration mode was not entered.";
}
