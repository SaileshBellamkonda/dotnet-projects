// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Samples.Database;

using Microsoft.Extensions.Hosting;

namespace GoldBull.LogMgmt.IngestService;

/// <summary>The entry point.</summary>
internal static class Program
{
	private static async Task<int> Main(string[] args)
	{
		try
		{
			IngestHost host = await IngestHost.StartAsync(args, Console.Out).ConfigureAwait(false);
			await using (host.ConfigureAwait(false))
			{
				await host.Application.WaitForShutdownAsync().ConfigureAwait(false);
			}

			return 0;
		}
		catch (SampleStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}
}
