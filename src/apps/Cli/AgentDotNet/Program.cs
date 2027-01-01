// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// The entry point of the agentdotnet command line tool.
/// </summary>
internal static class Program
{
	/// <summary>
	/// Runs the tool on the console.
	/// </summary>
	/// <param name="args">The arguments of the process: a command and its options.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code of the process; see <see cref="ToolExitCodes"/>.</returns>
	private static async Task<int> Main(string[] args)
	{
		// UTF-8 whatever the code page of the console is: Claude Code writes the input of a hook as UTF-8 JSON.
		using StreamReader input = new(Console.OpenStandardInput(), Encoding.UTF8);
		return await ToolApplication.RunAsync(args, input, Console.Out, Console.Error).ConfigureAwait(false);
	}
}
