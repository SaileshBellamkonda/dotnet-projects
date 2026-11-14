// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Reports the numbers a measured scenario produced, so they can be collected from a run: to the diagnostic messages of the test, and to a file when <c>NETTILLER_TEST_METRICS</c> names one.
/// </summary>
internal static class TestMetrics
{
	private static readonly Lock _gate = new();

	/// <summary>Reports one line.</summary>
	/// <param name="line">The line, without a line break.</param>
	internal static void Report(string line)
	{
		TestContext.Current.SendDiagnosticMessage(line);
		string? path = Environment.GetEnvironmentVariable("NETTILLER_TEST_METRICS");
		if (string.IsNullOrWhiteSpace(path))
		{
			return;
		}

		lock (_gate)
		{
			File.AppendAllText(path, line + Environment.NewLine);
		}
	}
}
