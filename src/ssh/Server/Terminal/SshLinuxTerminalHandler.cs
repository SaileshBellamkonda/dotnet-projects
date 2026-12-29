// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>
/// Runs shells and commands on Linux as processes of the server's account, on a pseudo-terminal when the client asked
/// for one.
/// </summary>
/// <remarks>
/// <para>
/// Without a pseudo-terminal, standard output and standard error stay separate streams. A process gets only the
/// variables of <see cref="SshTerminalOptions"/> and of the session, never the rest of the server's environment. A
/// program that cannot start fails the request and leaves no terminal behind.
/// </para>
/// <para>
/// A program leads its own session, with the variables named here and no descriptor of the server but its streams. The
/// shell is started as it is, not as a login shell, and reads no profile. A process that leaves the session, or changes
/// its account, is out of reach of the server. It needs glibc 2.34 or later on x86-64 or Arm64.
/// </para>
/// <para>
/// For a login to an operating system account it runs in the process of that account and nowhere else: the shell is the
/// account's, commands are run by it with <c>-c</c>, it starts in the account's home or <c>/</c> where there is none, and
/// neither <see cref="SshTerminalOptions.ShellPath"/> nor <see cref="SshTerminalOptions.InheritedVariables"/> is used.
/// </para>
/// <para>
/// A configured variable replaces one of the session, which replaces an inherited one. When child processes are not to
/// end with the session, what a finished program left behind runs on, and ending a running program ends its process
/// group and the foreground group of its terminal.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 6.2, 6.4, 6.5, 6.7, 6.9, 6.10 and 8, and RFC 4335 section 3.
/// </para>
/// </remarks>
[SupportedOSPlatform("linux")]
public sealed class SshLinuxTerminalHandler : ISshShellHandler, ISshCommandHandler
{
	private const string SYSTEM_SHELL = "/bin/sh";

	private readonly SshTerminalOptions _options;
	private readonly ILogger? _logger;

	/// <summary>Creates the handler.</summary>
	/// <param name="options">The shell, the environment and what happens to child processes.</param>
	/// <param name="loggerFactory">Makes the log of faults, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshLinuxTerminalHandler(SshTerminalOptions options, ILoggerFactory? loggerFactory = null)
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
	/// <exception cref="ArgumentException">Thrown when the command holds a zero character, which would cut it short.</exception>
	/// <exception cref="IOException">Thrown when the program cannot be started.</exception>
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		return command.Contains('\0', StringComparison.Ordinal)
			? throw new ArgumentException("The command holds a zero character.", nameof(command))
			: Start(session, command, cancellationToken);
	}

	private ValueTask<ISshSessionProgram> Start(ISshServerSession session, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		cancellationToken.ThrowIfCancellationRequested();
		SshAccount? account = session.User.Account;

		// A session of an account runs only in a process of that account, whoever asks for it here.
		if (account is not null && account.Id != SshLinuxNative.EffectiveUser().ToString(CultureInfo.InvariantCulture))
		{
			throw new IOException("This process is not that of the account.");
		}

		// The account's own shell, which may be one that refuses a login, and never the configured one in its place.
		string shell = account is null ? _options.ShellPath ?? SYSTEM_SHELL
			: account.Shell.Length == 0 ? SYSTEM_SHELL
			: account.Shell;
		string home = account?.HomeDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

		try
		{
			if (!Path.IsPathFullyQualified(shell))
			{
				throw new IOException("The path of the shell is not absolute.");
			}

			// The command is one argument of the shell; no command line is built from anything.
			SshLinuxSpawn.Started started = SshLinuxSpawn.Start(
				shell,
				command is null ? [shell] : [shell, "-c", command],
				Variables(session),
				Directory.Exists(home) ? home : "/",
				session.Terminal);

			return ValueTask.FromResult<ISshSessionProgram>(SshLinuxProgram.Run(started, _options, session));
		}
		catch (IOException exception)
		{
			SshTerminalLog.NotStarted(_logger, shell, exception.GetType().Name, exception.HResult);

			throw;
		}
	}

	// From nothing: the server's variables that are named, the session's, then the configured ones, which win.
	private Dictionary<string, string> Variables(ISshServerSession session)
	{
		Dictionary<string, string> variables = new(StringComparer.Ordinal);

		bool account = session.User.Account is not null;

		// The environment of an account is built where its process is, so that nothing of this one's is taken over.
		foreach (string name in account ? [] : _options.InheritedVariables)
		{
			if (Environment.GetEnvironmentVariable(name) is { } value)
			{
				variables[name] = value;
			}
		}

		if (session.Terminal is { Type.Length: > 0 } terminal)
		{
			variables["TERM"] = terminal.Type;
		}

		IEnumerable<KeyValuePair<string, string>> configured = account
			? _options.Environment.Where(static one => one.Key is not ("HOME" or "USER" or "LOGNAME" or "SHELL"))
			: _options.Environment;

		foreach ((string name, string value) in session.Environment.Concat(configured))
		{
			variables[name] = value;
		}

		// A name with '=' would set another variable, and a zero would cut the text short.
		foreach ((string name, string value) in variables.ToArray())
		{
			if (name.Length == 0 || name.AsSpan().ContainsAny('=', '\0') || value.Contains('\0', StringComparison.Ordinal))
			{
				variables.Remove(name);
			}
		}

		return variables;
	}
}
