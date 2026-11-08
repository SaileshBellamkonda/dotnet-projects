// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The telemetry that the steps before produced, seen by in-process listeners: the spans of the operations, the measurements of the instruments, and the entries that the
/// source-generated log methods wrote (which carry no secret).
/// </summary>
internal static class TelemetryStep
{
	private static readonly string[] _expectedSpans =
	[
		NetTillerTelemetryNames.SPAN_CONNECT,
		NetTillerTelemetryNames.SPAN_COMMAND,
		NetTillerTelemetryNames.SPAN_CONFIG_GET,
		NetTillerTelemetryNames.SPAN_CONFIG_SEND,
		NetTillerTelemetryNames.SPAN_DETECT,
	];

	private static readonly string[] _expectedInstruments =
	[
		NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS,
		NetTillerTelemetryNames.METRIC_COMMAND_RUNS,
		NetTillerTelemetryNames.METRIC_CONNECT_DURATION,
		NetTillerTelemetryNames.METRIC_COMMAND_DURATION,
		NetTillerTelemetryNames.METRIC_POOL_HITS,
		NetTillerTelemetryNames.METRIC_POOL_MISSES,
	];

	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		cancellationToken.ThrowIfCancellationRequested();

		SmokeOutput.Section("telemetry");
		HashSet<string> spans = new(host.Spans, StringComparer.Ordinal);
		foreach (string span in _expectedSpans)
		{
			SmokeOutput.Check("span " + span + " was recorded", spans.Contains(span));
		}

		foreach (string instrument in _expectedInstruments)
		{
			SmokeOutput.Check("instrument " + instrument + " measured", host.Measurements.TryGetValue(instrument, out long total) && total > 0);
		}

		IReadOnlyList<(LogLevel Level, int EventId, string Message)> entries = SmokeLogs.Entries;
		SmokeOutput.Check("the generated log methods wrote entries", entries.Count > 0);
		string[] secrets = [ScriptedTelnetDevice.ACCOUNT_PASSWORD, "not-the-password", "Sm0keCommunity", "Qm4zTb8LcWn2PdYe6RjXa1"];
		SmokeOutput.Check("no log entry carries a secret", entries.All(entry => secrets.All(secret => !entry.Message.Contains(secret, StringComparison.Ordinal))));
		SmokeOutput.Check("no log entry carries the text of the device", entries.All(static entry => !entry.Message.Contains("Smoke Edition", StringComparison.Ordinal)));
		return Task.CompletedTask;
	}
}
