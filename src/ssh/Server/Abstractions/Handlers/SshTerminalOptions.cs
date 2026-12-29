// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// The settings of the built-in terminal handler, which runs shells and commands as processes of the server's account.
/// </summary>
/// <remarks>
/// <para>
/// A process gets the variables named here and those authorization allowed the client to set, and no other of the
/// server's environment. It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2, 6.4 and 6.5.
/// </para>
/// </remarks>
public sealed class SshTerminalOptions
{
	/// <summary>Gets or sets the program that is the shell.</summary>
	/// <value><see langword="null"/>, the default, for the system's shell.</value>
	public string? ShellPath { get; set; }

	/// <summary>Gets the variables every process gets.</summary>
	/// <value>Name and value.</value>
	public IDictionary<string, string> Environment { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Gets the names of the server's variables that processes get too.</summary>
	/// <value>Empty by default.</value>
	public IList<string> InheritedVariables { get; } = [];

	/// <summary>Gets or sets a value that indicates whether processes a program started end with the session.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool EndChildProcesses { get; set; } = true;

	/// <summary>Gets or sets how long a process has to end before it is killed.</summary>
	/// <value>5 seconds by default.</value>
	public TimeSpan TerminationTimeout { get; set; } = TimeSpan.FromSeconds(5);
}
