#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

namespace GoldBull.Berth.Runtimes.Wsl;

/// <summary>
/// Builds and starts <c>wsl.exe</c> commands.
/// </summary>
internal static class WslCli
{
	/// <summary>
	/// The name of the command.
	/// </summary>
	public const string Executable = "wsl.exe";

	// Without it wsl.exe writes its own messages and lists in UTF-16.
	private static readonly Dictionary<string, string> Variables = new(StringComparer.Ordinal) { ["WSL_UTF8"] = "1" };

	/// <summary>
	/// Creates a command.
	/// </summary>
	/// <param name="arguments">The arguments.</param>
	/// <returns>The command.</returns>
	public static CliCommand Command(params IReadOnlyList<string> arguments)
		=> new(Executable, arguments) { Environment = Variables };

	/// <summary>
	/// Creates a command that runs a program inside a distribution, as root and without a shell.
	/// </summary>
	/// <param name="distribution">The distribution.</param>
	/// <param name="program">The full path of the program, followed by its arguments.</param>
	/// <returns>The command.</returns>
	public static CliCommand Exec(string distribution, params IReadOnlyList<string> program)
		=> Command(["--distribution", distribution, "--user", "root", "--exec", .. program]);

	/// <summary>
	/// Runs a command and fails when it does not succeed.
	/// </summary>
	/// <param name="runner">The runner that starts the command.</param>
	/// <param name="command">The command.</param>
	/// <param name="action">What the command is for, as the message of a failure words it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the result of the command.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the command fails.</exception>
	public static async Task<CliResult> RunAsync(ICliRunner runner, CliCommand command, string action, CancellationToken cancellationToken = default)
	{
		CliResult result = await runner.CaptureAsync(command, cancellationToken)
			.ConfigureAwait(false);

		if (result.ExitCode == 0)
		{
			return result;
		}

		// wsl.exe writes its own errors to the standard output.
		string message = string.IsNullOrWhiteSpace(result.ErrorText) ? result.OutputText : result.ErrorText;

		throw new InvalidOperationException($"Could not {action}: wsl.exe ended with code {result.ExitCode}. {message.Trim()}");
	}
}
