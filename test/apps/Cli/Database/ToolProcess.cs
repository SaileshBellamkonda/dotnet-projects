// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Runs the tool as a process, the way an operator runs it.
/// </summary>
internal static class ToolProcess
{
	internal const string CONNECTION_VARIABLE = "GOLDBULL_DB_CONNECTION";

	private const string PROGRAM_ASSEMBLY_FILE = "GoldBull.Apps.Cli.Database.dll";

	/// <summary>
	/// Runs the tool and waits for it to end.
	/// </summary>
	/// <param name="connectionVariable">The value of <see cref="CONNECTION_VARIABLE"/>, or <see langword="null"/> to leave it unset.</param>
	/// <param name="arguments">The arguments of the tool.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code and what the process wrote.</returns>
	internal static async Task<ToolRun> RunAsync(string? connectionVariable, params string[] arguments)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ProcessStartInfo startInfo = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};

		startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, PROGRAM_ASSEMBLY_FILE));
		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		startInfo.Environment.Remove(CONNECTION_VARIABLE);
		if (connectionVariable is not null)
		{
			startInfo.Environment[CONNECTION_VARIABLE] = connectionVariable;
		}

		using Process process = Process.Start(startInfo)!;
		Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
		Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
		await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

		return new ToolRun(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
	}
}

/// <summary>
/// The outcome of one run of the tool.
/// </summary>
/// <param name="ExitCode">The exit code of the process.</param>
/// <param name="Output">What the process wrote to standard output.</param>
/// <param name="Error">What the process wrote to standard error.</param>
internal sealed record ToolRun(int ExitCode, string Output, string Error);
