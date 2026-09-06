// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Which of the session's configured secrets a driver hook asks the context to type.
/// </summary>
/// <remarks>
/// A hook never handles the text of a secret: it names the secret, and the engine looks it up, writes it, registers it with the scrubber, and keeps it out of logs, transcripts, and
/// exception text.
/// </remarks>
public enum DriverSecret
{
	/// <summary>The login password of the session (a Telnet password prompt, a keyboard-interactive-style question after the shell opened, a password-change dialog that asks for the old one).</summary>
	Password = 0,

	/// <summary>The enable secret: the privileged-mode password, or the <c>sudo</c> password on Linux.</summary>
	PrivilegedModeSecret = 1,
}
