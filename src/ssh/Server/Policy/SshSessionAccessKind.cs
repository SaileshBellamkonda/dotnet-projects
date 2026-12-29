// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// What a session rule is about.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 5; RFC 4254 sections 6.4 and 6.5.
/// </para>
/// </remarks>
public enum SshSessionAccessKind
{
	/// <summary>Logging in.</summary>
	Login = 0,

	/// <summary>A shell.</summary>
	Shell = 1,

	/// <summary>One command of <c>exec</c>.</summary>
	Command = 2,

	/// <summary>A subsystem, such as <c>sftp</c>.</summary>
	Subsystem = 3,

	/// <summary>A variable of an <c>env</c> request, by its name.</summary>
	Environment = 4,
}
