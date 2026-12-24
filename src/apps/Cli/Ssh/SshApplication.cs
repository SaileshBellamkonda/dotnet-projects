// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>
/// The command line tool: generates keys, records host keys, transfers files over SFTP and hosts a server.
/// </summary>
/// <remarks>
/// <para>The commands are:</para>
/// <code>
/// keygen --out FILE [--type ecdsa|rsa] [--bits N] [--overwrite] [--unencrypted]
/// add-host HOST[:PORT] --fingerprint SHA256:... --known-hosts FILE
/// sftp get USER@HOST[:PORT] REMOTE LOCAL [--recursive] [--overwrite]
/// sftp put USER@HOST[:PORT] LOCAL REMOTE [--overwrite]
/// sftp ls USER@HOST[:PORT] REMOTE
///     each sftp command: --known-hosts FILE [--identity FILE]
/// serve --config FILE [--accept-weak]
///     every command: [--verbose]
/// </code>
/// <para>
/// <c>keygen</c> writes an ECDSA nistp256 key unless told otherwise, the private key to <c>FILE</c> and the public key to
/// <c>FILE.pub</c>, and prints the fingerprint. Without <c>--identity</c> a password is asked for. No passphrase or
/// password is ever an argument. A failed SFTP request prints the name of its status code.
/// </para>
/// <para>The configuration of <c>serve</c> is a JSON object. A relative path is below the folder of the file.</para>
/// <code>
/// {
///   "listen": ["127.0.0.1"],        // addresses; the loopback addresses when left out
///   "port": 2222,                   // 2222 when left out; 0 takes a free port
///   "hostKeys": ["host_key"],
///   "legacyAlgorithms": false,      // weak
///   "allowPrivilegedShell": false,  // needed for shell or exec when the server runs as root or elevated
///   "users": [
///     {
///       "name": "alice",
///       "authorizedKeys": "alice.keys",
///       "noAuthentication": false,  // weak
///       "sftpRoot": "files",        // no SFTP when left out
///       "shell": false,
///       "exec": false,
///       "forwarding": false
///     }
///   ]
/// }
/// </code>
/// <para>
/// <c>authorizedKeys</c> is an authorized keys store of the libraries, in which the entries of the user count. A
/// forwarding the server listens for is on a loopback address only. A host key that is encrypted has its passphrase
/// asked for.
/// </para>
/// <para>
/// Shells and commands run as the account <c>serve</c> itself runs as, whichever user logged in: a user with
/// <c>shell</c> or <c>exec</c> can do all that this account can. No <c>sftpRoot</c> may hold the configuration, a host key
/// or an authorized keys store. On Linux the configuration and every private key file may be written by their owner only.
/// SIGINT and SIGTERM stop the server.
/// </para>
/// <para>
/// A setting not named here is an error. A weak setting stops the start unless <c>--accept-weak</c> is given. The server
/// writes <c>listening on ADDRESS:PORT</c> for each address once it accepts connections, and a cancellation drains it.
/// </para>
/// </remarks>
internal static class SshApplication
{
	private const string USAGE = """
		usage:
		  keygen --out FILE [--type ecdsa|rsa] [--bits N] [--overwrite] [--unencrypted]
		  add-host HOST[:PORT] --fingerprint SHA256:... --known-hosts FILE
		  sftp get USER@HOST[:PORT] REMOTE LOCAL [--recursive] [--overwrite]
		  sftp put USER@HOST[:PORT] LOCAL REMOTE [--overwrite]
		  sftp ls USER@HOST[:PORT] REMOTE
		      each sftp command: --known-hosts FILE [--identity FILE]
		  serve --config FILE [--accept-weak]
		      every command: [--verbose]
		Passphrases and passwords are asked for, or read from standard input.
		""";

	/// <summary>Runs one command.</summary>
	/// <param name="arguments">The arguments of the process: a command and its options.</param>
	/// <param name="terminal">The terminal to talk to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code of the process; see <see cref="ExitCodes"/>.</returns>
	internal static async Task<int> RunAsync(IReadOnlyList<string> arguments, ICliTerminal terminal, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(arguments);
		ArgumentNullException.ThrowIfNull(terminal);

		if (!CommandLine.TryParse(arguments, out CommandLine? commandLine, out string? problem))
		{
			return Usage(terminal, problem);
		}

		try
		{
			return commandLine.Command switch
			{
				"keygen" => await KeyGenerationCommand.RunAsync(commandLine, terminal, cancellationToken).ConfigureAwait(false),
				"add-host" => await AddHostCommand.RunAsync(commandLine, terminal, cancellationToken).ConfigureAwait(false),
				"serve" => await ServerCommand.RunAsync(commandLine, terminal, cancellationToken).ConfigureAwait(false),
				_ => await SftpCommand.RunAsync(commandLine, terminal, cancellationToken).ConfigureAwait(false),
			};
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The messages of these name a path, never a secret.
			await terminal.Error.WriteLineAsync($"error: {ServerText.Escape(exception.Message)}").ConfigureAwait(false);

			return ExitCodes.OPERATION_FAILED;
		}
		catch (Exception exception) when (exception is SshException or SocketException)
		{
			// A file that cannot be used, such as an identity; a command that connects reports its own failures.
			await terminal.Error.WriteLineAsync($"error: {ServerText.Escape(exception.Message)}").ConfigureAwait(false);

			return commandLine.Command == "add-host" ? ExitCodes.CONNECTION_FAILED : ExitCodes.OPERATION_FAILED;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			await terminal.Error.WriteLineAsync("error: canceled.").ConfigureAwait(false);

			return ExitCodes.OPERATION_FAILED;
		}
	}

	/// <summary>Says what is wrong and how the tool is used, on standard error.</summary>
	/// <param name="terminal">The terminal to talk to.</param>
	/// <param name="problem">What is wrong. It holds no argument.</param>
	/// <returns><see cref="ExitCodes.USAGE_ERROR"/>.</returns>
	internal static int Usage(ICliTerminal terminal, string problem)
	{
		terminal.Error.WriteLine($"error: {problem}");
		terminal.Error.WriteLine(USAGE);

		return ExitCodes.USAGE_ERROR;
	}
}
