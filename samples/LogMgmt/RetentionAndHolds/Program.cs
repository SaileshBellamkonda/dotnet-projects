// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.LogMgmt.Samples.Database;

namespace GoldBull.LogMgmt.RetentionAndHolds;

/// <summary>The entry point.</summary>
internal static class Program
{
	private static async Task<int> Main(string[] args)
	{
		try
		{
			_ = await RetentionDemo.RunAsync(args, Console.Out).ConfigureAwait(false);
			return 0;
		}
		catch (SampleStartupException exception)
		{
			await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return 1;
		}
	}
}
