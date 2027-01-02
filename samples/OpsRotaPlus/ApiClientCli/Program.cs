// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.ApiClientCli;

/// <summary>The entry point.</summary>
internal static class Program
{
	private static async Task<int> Main(string[] args)
	{
		using CancellationTokenSource stop = new();
		Console.CancelKeyPress += (_, pressed) =>
		{
			pressed.Cancel = true;
			stop.Cancel();
		};

		// The token comes from the environment only: a command line stays in the history of a shell.
		return await Cli.RunAsync(
			args,
			Environment.GetEnvironmentVariable("Sample__Url"),
			Environment.GetEnvironmentVariable("Sample__Token"),
			Console.Out,
			Console.Error,
			stop.Token).ConfigureAwait(false);
	}
}
