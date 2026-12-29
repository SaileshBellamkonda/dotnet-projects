// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// A rule about logging in, shells, commands, subsystems or variables.
/// </summary>
/// <remarks>
/// <para>
/// A command rule compares the whole string that the handler receives, ordinally and with case. No shell reads it, so
/// no rule tries to read it as one. What a rule for a shell also grants is said by <see cref="SshAccessPolicy"/>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.5.
/// </para>
/// </remarks>
public sealed class SshSessionAccessRule
{
	/// <summary>Gets or sets what the rule does.</summary>
	/// <value><see cref="SshAccessRuleEffect.Deny"/> by default.</value>
	public SshAccessRuleEffect Effect { get; set; }

	/// <summary>Gets or sets what the rule is about.</summary>
	/// <value><see cref="SshSessionAccessKind.Login"/> by default.</value>
	public SshSessionAccessKind Kind { get; set; }

	/// <summary>Gets or sets the command, subsystem or variable name.</summary>
	/// <value>
	/// <see langword="null"/>, the default, for every one; a rule that lets a variable through has to name it. A server
	/// does not start with an empty one, or with one on a rule about logging in or a shell.
	/// </value>
	public string? Value { get; set; }

	/// <summary>Gets or sets the user the rule is for.</summary>
	/// <value><see langword="null"/>, the default, for every user.</value>
	public string? UserName { get; set; }
}
