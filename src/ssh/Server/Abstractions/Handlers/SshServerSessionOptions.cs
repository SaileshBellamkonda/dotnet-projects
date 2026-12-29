// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The limits of what a client can set up before a program starts.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.4.
/// </para>
/// </remarks>
public sealed class SshServerSessionOptions
{
	/// <summary>Gets or sets the most environment variables of one session.</summary>
	/// <value>32 by default.</value>
	public int MaximumEnvironmentVariables { get; set; } = 32;

	/// <summary>Gets or sets the longest value of an environment variable.</summary>
	/// <value>In bytes; 4096 by default.</value>
	public int MaximumEnvironmentValueLength { get; set; } = 4096;

	/// <summary>Gets or sets the longest terminal type of a pseudo-terminal request.</summary>
	/// <value>
	/// In bytes; 64 by default. A request with a longer type, or with a type that holds a control character or a path
	/// separator, is answered with failure.
	/// </value>
	public int MaximumTerminalTypeLength { get; set; } = 64;
}
