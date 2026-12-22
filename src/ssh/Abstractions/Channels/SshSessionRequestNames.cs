// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Channels;

/// <summary>
/// The names of the requests of a session channel.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6; RFC 4335 section 3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshSessionRequestNames
{
	/// <summary>A pseudo-terminal.</summary>
	public const string PSEUDO_TERMINAL = "pty-req";

	/// <summary>An environment variable.</summary>
	public const string ENVIRONMENT = "env";

	/// <summary>Start the user's shell.</summary>
	public const string SHELL = "shell";

	/// <summary>Start a command.</summary>
	public const string EXEC = "exec";

	/// <summary>Start a subsystem.</summary>
	public const string SUBSYSTEM = "subsystem";

	/// <summary>The window changed size.</summary>
	public const string WINDOW_CHANGE = "window-change";

	/// <summary>Deliver a signal.</summary>
	public const string SIGNAL = "signal";

	/// <summary>The exit status of the program.</summary>
	public const string EXIT_STATUS = "exit-status";

	/// <summary>The signal that ended the program.</summary>
	public const string EXIT_SIGNAL = "exit-signal";

	/// <summary>Who does flow control.</summary>
	public const string FLOW_CONTROL = "xon-xoff";

	/// <summary>Send a break.</summary>
	public const string BREAK = "break";
}
