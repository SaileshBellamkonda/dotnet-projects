// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// The settings of authentication on a server.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it, and a connection copies it when it starts. The limits on attempts
/// and time are in <see cref="SshLimits"/>.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.4; RFC 4256 section 3.4.
/// </para>
/// </remarks>
public sealed class SshServerOptions
{
	/// <summary>Gets or sets the banner sent before authentication.</summary>
	/// <value><see langword="null"/>, the default, to send none.</value>
	public string? Banner { get; set; }

	/// <summary>Gets or sets how long a failed keyboard-interactive answer is held back.</summary>
	/// <value>2 seconds by default.</value>
	public TimeSpan InteractiveFailureDelay { get; set; } = TimeSpan.FromSeconds(2);

	/// <summary>Gets or sets a value that indicates whether root and members of the administrators can log in.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowAdministratorLogin { get; set; }

	/// <summary>Gets or sets how long a held request waits for an approver.</summary>
	/// <value>5 minutes by default, after which it is denied.</value>
	public TimeSpan ApprovalTimeout { get; set; } = TimeSpan.FromMinutes(5);
}
