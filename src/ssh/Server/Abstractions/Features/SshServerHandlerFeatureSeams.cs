// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// The seams of the listener, host keys and session handlers of a server.
/// </summary>
/// <remarks>
/// <para>
/// Subsystems, forwarding and channel types use the seams both roles share.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshServerHandlerFeatureSeams
{
	/// <summary>Host key providers, keyed.</summary>
	public const string HOST_KEY = "host-key";

	/// <summary>What starts shells, exclusive.</summary>
	public const string SHELL_HANDLER = "shell-handler";

	/// <summary>What starts commands, exclusive.</summary>
	public const string COMMAND_HANDLER = "command-handler";

	/// <summary>What gives environment variables to sessions, keyed.</summary>
	public const string SESSION_ENVIRONMENT = "session-environment";

	/// <summary>The limits of sessions.</summary>
	public const string SESSION_OPTIONS = "session-options";

	/// <summary>What opens the listener, exclusive.</summary>
	public const string LISTENER = "server-listener";

	/// <summary>Where the built-in listener listens.</summary>
	public const string LISTEN_OPTIONS = "listen-options";
}
