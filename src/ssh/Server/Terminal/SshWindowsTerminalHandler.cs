// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>
/// Runs shells and commands on Windows as processes of the server's account, on a pseudo-console when the client asked
/// for a terminal.
/// </summary>
/// <remarks>
/// <para>
/// Without a pseudo-terminal, standard output and standard error stay separate streams. A process gets only the
/// variables of <see cref="SshTerminalOptions"/> and of the session, never the rest of the server's environment.
/// Terminal modes and signals that have no console counterpart are ignored.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2, 6.4, 6.5, 6.7, 6.9, 6.10 and 8, and RFC 4335 section 3.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SshWindowsTerminalHandler : ISshShellHandler, ISshCommandHandler
{
	/// <summary>Creates the handler.</summary>
	/// <param name="options">The shell, the environment and what happens to child processes.</param>
	/// <param name="loggerFactory">Makes the log of faults, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshWindowsTerminalHandler(SshTerminalOptions options, ILoggerFactory? loggerFactory = null) => throw new NotImplementedException();

	/// <summary>Starts the shell of a session.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the running shell.</returns>
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Starts a command, which the shell of the server's account runs.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command exactly as the client sent it.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the running command.</returns>
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
