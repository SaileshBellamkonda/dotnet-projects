// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// The entry point of the command line tool that deploys the PostgreSQL schema scripts.
/// </summary>
/// <seealso cref="DatabaseApplication"/>
internal static class Program
{
	/// <summary>
	/// Runs the tool on the real standard streams and turns Ctrl+C into a cancellation.
	/// </summary>
	/// <param name="args">The arguments of the process: a command and its options.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code of the process; see <see cref="ExitCodes"/>.</returns>
	private static async Task<int> Main(string[] args)
	{
		using CancellationTokenSource cancellation = new();

		ConsoleCancelEventHandler onCancel = (_, e) =>
		{
			e.Cancel = true;
			cancellation.Cancel();
		};

		Console.CancelKeyPress += onCancel;
		try
		{
			Stream standardOutput = Console.OpenStandardOutput();
			await using (standardOutput.ConfigureAwait(false))
			{
				Stream standardError = Console.OpenStandardError();
				await using (standardError.ConfigureAwait(false))
				{
					return await DatabaseApplication.RunAsync(
						args,
						Environment.GetEnvironmentVariable(DatabaseApplication.CONNECTION_VARIABLE),
						standardOutput,
						standardError,
						cancellation.Token).ConfigureAwait(false);
				}
			}
		}
		finally
		{
			Console.CancelKeyPress -= onCancel;
		}
	}
}
