// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// Restrictions a verifier can put on a login that RFC 4819 has no attribute for.
/// </summary>
/// <remarks>
/// <para>
/// A verifier puts them in <see cref="SshPublicKeyVerification.Options"/> beside the attributes of RFC 4819, marked
/// critical, and the server applies them to what is asked after the login. An option is in force whatever its value is.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshRestrictionNames
{
	/// <summary>No pseudo-terminal: <c>pty-req</c> is refused.</summary>
	public const string NO_TERMINAL = SshAuthorizedKeyOption.NO_TERMINAL;

	/// <summary>
	/// The command of <c>command-override</c> also runs in place of every subsystem. Without this option a forced command
	/// only refuses subsystems, or runs beside those a <c>subsystem</c> attribute lists. It does nothing where no
	/// <c>command-override</c> is set.
	/// </summary>
	public const string FORCED_SUBSYSTEM = $"command-override-subsystem@{SshPrivateNames.DOMAIN}";

	/// <summary>
	/// The key of the login stops working at the time the value holds. The public key subsystem is refused to it, as a key
	/// added through the subsystem would outlive that time.
	/// </summary>
	public const string EXPIRES = $"expires@{SshPrivateNames.DOMAIN}";
}
