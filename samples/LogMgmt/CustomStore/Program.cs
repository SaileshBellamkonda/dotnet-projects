// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.LogMgmt.CustomStore;

/// <summary>The entry point.</summary>
internal static class Program
{
	private static async Task Main(string[] args)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
		string? directory = configuration["Sample:Store:Directory"];
		if (!string.IsNullOrWhiteSpace(directory))
		{
			await StoreDemo.RunAsync(directory, Console.Out).ConfigureAwait(false);
			return;
		}

		DirectoryInfo temporary = System.IO.Directory.CreateTempSubdirectory("goldbull-logs-");
		try
		{
			await StoreDemo.RunAsync(temporary.FullName, Console.Out).ConfigureAwait(false);
		}
		finally
		{
			temporary.Delete(recursive: true);
		}
	}
}
