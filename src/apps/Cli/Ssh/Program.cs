// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>
/// The entry point of the command line tool.
/// </summary>
/// <seealso cref="SshApplication"/>
internal static class Program
{
	/// <summary>
	/// Runs the tool on the console and turns Ctrl+C, which is SIGINT on Linux, into a cancellation.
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
			return await SshApplication.RunAsync(args, new ConsoleTerminal(), cancellation.Token).ConfigureAwait(false);
		}
		finally
		{
			Console.CancelKeyPress -= onCancel;
		}
	}
}
