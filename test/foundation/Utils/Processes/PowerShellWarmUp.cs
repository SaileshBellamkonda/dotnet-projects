// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

[assembly: AssemblyFixture(typeof(GoldBull.Utils.Processes.PowerShellWarmUp))]

namespace GoldBull.Utils.Processes;

/// <summary>
/// Starts Windows PowerShell once before the tests run. Its first start on a hosted runner can take longer than the
/// minute a test gives a script.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit creates an assembly fixture, which has to be public.")]
public sealed class PowerShellWarmUp : IAsyncLifetime
{
	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		if (!OperatingSystem.IsWindows())
		{
			return;
		}

		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		ProcessStartInfo start = new(ProcessRunnerTestScripts.PowerShell, ["-NoProfile", "-NonInteractive", "-Command", "New-Object object | Out-Null"]);

		// The environment the scripts of the tests get.
		start.Environment.Clear();
		foreach (KeyValuePair<string, string> variable in ProcessRunnerTestScripts.Environment())
		{
			start.Environment[variable.Key] = variable.Value;
		}

		long started = Stopwatch.GetTimestamp();
		using Process process = Process.Start(start)!;
		await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);

		Console.WriteLine($"The first start of Windows PowerShell took {Stopwatch.GetElapsedTime(started).TotalSeconds:0} seconds.");
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
