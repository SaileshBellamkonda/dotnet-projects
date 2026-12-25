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
/// Terminal modes and signals that have no console counterpart are ignored; <c>INT</c> and a break type the console's
/// interrupt key, and <c>KILL</c> ends the processes.
/// </para>
/// <para>
/// A program starts inside a job object, which whatever it starts cannot leave. The command processor gets the command
/// as it was sent, and another shell gets it as the one argument after <c>-c</c>. A console does not tell whether it
/// echoes, so typed input of a session with one is not recorded unless the recorder keeps all input. It needs
/// Windows 10 version 1809 or Windows Server 2019.
/// </para>
/// <para>
/// Besides the variables of the options and the session, a process gets <c>SystemRoot</c> and a <c>PATH</c> of the
/// system's own folders, without which Windows programs do not run. Each can be replaced.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2, 6.4, 6.5, 6.7, 6.9, 6.10 and 8, and RFC 4335 section 3.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SshWindowsTerminalHandler : ISshShellHandler, ISshCommandHandler
{
	private readonly SshTerminalOptions _options;
	private readonly ILogger? _logger;

	/// <summary>Creates the handler.</summary>
	/// <param name="options">The shell, the environment and what happens to child processes.</param>
	/// <param name="loggerFactory">Makes the log of faults, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshWindowsTerminalHandler(SshTerminalOptions options, ILoggerFactory? loggerFactory = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
		_logger = loggerFactory?.CreateLogger("GoldBull.Ssh.Server.Terminal");
	}

	/// <summary>Starts the shell of a session.</summary>
	/// <param name="session">The session.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the running shell.</returns>
	/// <exception cref="IOException">Thrown when the program cannot be started.</exception>
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
		Start(session, null, cancellationToken);

	/// <summary>Starts a command, which the shell of the server's account runs.</summary>
	/// <param name="session">The session.</param>
	/// <param name="command">The command exactly as the client sent it.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the running command.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when the command is too long or holds a character that would cut it short.
	/// </exception>
	/// <exception cref="IOException">Thrown when the program cannot be started.</exception>
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		return Start(session, command, cancellationToken);
	}

	private ValueTask<ISshSessionProgram> Start(ISshServerSession session, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		cancellationToken.ThrowIfCancellationRequested();
		string shell = _options.ShellPath ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

		try
		{
			if (!Path.IsPathFullyQualified(shell))
			{
				throw new IOException("The path of the shell is not absolute.");
			}

			SshWindowsSpawn.Started started = SshWindowsSpawn.Start(
				shell,
				SshWindowsLaunch.CommandLine(shell, command),
				SshWindowsLaunch.EnvironmentBlock(Variables(session)),
				Directory.Exists(home) ? home : Environment.SystemDirectory,
				_options.EndChildProcesses,
				session.Terminal?.Size);

			return ValueTask.FromResult<ISshSessionProgram>(SshWindowsProgram.Run(started, _options, session));
		}
		catch (IOException exception)
		{
			SshTerminalLog.NotStarted(_logger, shell, exception.GetType().Name, exception.HResult);

			throw;
		}
	}

	// The system's base, the server's variables that are named, the session's, then the configured ones, which win.
	private IEnumerable<KeyValuePair<string, string>> Variables(ISshServerSession session)
	{
		string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
		string system = Environment.SystemDirectory;
		yield return new("SystemRoot", windows);
		yield return new("PATH", string.Join(';', system, windows, Path.Combine(system, "Wbem"), Path.Combine(system, "WindowsPowerShell", "v1.0")));

		foreach (string name in _options.InheritedVariables)
		{
			if (Environment.GetEnvironmentVariable(name) is { } value)
			{
				yield return new(name, value);
			}
		}

		if (session.Terminal is { Type.Length: > 0 } terminal)
		{
			yield return new("TERM", terminal.Type);
		}

		foreach (KeyValuePair<string, string> variable in session.Environment.Concat(_options.Environment))
		{
			yield return variable;
		}
	}
}
