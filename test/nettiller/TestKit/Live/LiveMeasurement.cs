// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// One measured session: the wall time of each step of the life of a connection, taken through the public API only.
/// </summary>
/// <param name="Connect">Opening the connection (SSH handshake, login, banner, session preparation).</param>
/// <param name="Show">One show command.</param>
/// <param name="ConfigEnter">Entering configuration mode, or <see langword="null"/> when the node has none.</param>
/// <param name="ConfigExit">Leaving configuration mode, or <see langword="null"/> when the node has none.</param>
/// <param name="Close">Disposing the session.</param>
internal sealed record LiveSample(TimeSpan Connect, TimeSpan Show, TimeSpan? ConfigEnter, TimeSpan? ConfigExit, TimeSpan Close)
{
	/// <summary>Gets entering and leaving configuration mode together, or <see langword="null"/> when the node has none.</summary>
	public TimeSpan? ConfigEnterAndExit => ConfigEnter is { } enter && ConfigExit is { } exit ? enter + exit : null;
}

/// <summary>
/// The measurement helpers of the Core-only live tier: session timing with median and p95, native-JSON probes, and a report that goes to a file.
/// </summary>
/// <remarks>
/// <para>
/// The numbers go to a file, not only to the test output, because the test runner shows the output of a passing test only on request. The directory is the environment variable
/// <c>NETTILLER_LIVE_REPORT_DIR</c> (default: <c>live-report</c> next to the test assembly). This is where a measurement is written; it does not switch any test on or off.
/// </para>
/// <para>
/// The p95 is the nearest-rank percentile: of 20 samples it is the 19th smallest.
/// </para>
/// </remarks>
internal static class LiveMeasurement
{
	/// <summary>The environment variable that names the report directory.</summary>
	internal const string REPORT_DIRECTORY_VARIABLE = "NETTILLER_LIVE_REPORT_DIR";

	private const int PROBE_LINES = 20;

	private const int PROBE_LINE_LENGTH = 220;

	/// <summary>Opens one session on the node, times each step of its life, and closes it.</summary>
	/// <param name="factory">The session factory under test.</param>
	/// <param name="node">The node.</param>
	/// <param name="cancellationToken">A token that abandons the measurement.</param>
	/// <returns>The sample.</returns>
	public static async Task<LiveSample> MeasureAsync(IDeviceSessionFactory factory, LiveNode node, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(node);

		Stopwatch stopwatch = Stopwatch.StartNew();
		DeviceSession session = await factory.ConnectAsync(node.Connection, cancellationToken);
		TimeSpan connect = stopwatch.Elapsed;
		TimeSpan show;
		TimeSpan? enter = null;
		TimeSpan? exit = null;
		TimeSpan close;
		try
		{
			stopwatch.Restart();
			_ = await session.SendCommandAsync(node.ShowCommand, null, cancellationToken);
			show = stopwatch.Elapsed;

			if (node.HasConfigMode)
			{
				stopwatch.Restart();
				_ = await session.EnterConfigModeAsync(null, cancellationToken);
				enter = stopwatch.Elapsed;

				stopwatch.Restart();
				_ = await session.ExitConfigModeAsync(cancellationToken);
				exit = stopwatch.Elapsed;
			}
		}
		finally
		{
			stopwatch.Restart();
			await session.DisposeAsync();
			close = stopwatch.Elapsed;
		}

		return new LiveSample(connect, show, enter, exit, close);
	}

	/// <summary>Measures a node over a number of sessions, after warm-up sessions that are reported separately.</summary>
	/// <param name="factory">The session factory under test.</param>
	/// <param name="node">The node.</param>
	/// <param name="warmups">How many sessions run first and are kept out of the statistics (the first of them is the cold one).</param>
	/// <param name="runs">How many sessions are measured.</param>
	/// <param name="cancellationToken">A token that abandons the measurement.</param>
	/// <returns>The warm-up samples and the measured samples.</returns>
	public static async Task<(IReadOnlyList<LiveSample> Warmups, IReadOnlyList<LiveSample> Samples)> MeasureManyAsync(IDeviceSessionFactory factory, LiveNode node, int warmups, int runs, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(node);
		ArgumentOutOfRangeException.ThrowIfNegative(warmups);
		ArgumentOutOfRangeException.ThrowIfLessThan(runs, 1);

		List<LiveSample> warm = [];
		for (int index = 0; index < warmups; index++)
		{
			warm.Add(await MeasureAsync(factory, node, cancellationToken));
		}

		List<LiveSample> measured = [];
		for (int index = 0; index < runs; index++)
		{
			measured.Add(await MeasureAsync(factory, node, cancellationToken));
		}

		return (warm, measured);
	}

	/// <summary>Gets the median of a list of values.</summary>
	/// <param name="values">The values; at least one.</param>
	/// <returns>The median (the mean of the two middle values for an even count).</returns>
	public static double Median(IEnumerable<double> values)
	{
		ArgumentNullException.ThrowIfNull(values);

		double[] sorted = [.. values.Order()];
		ArgumentOutOfRangeException.ThrowIfZero(sorted.Length);
		int middle = sorted.Length / 2;
		return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
	}

	/// <summary>Gets the nearest-rank 95th percentile of a list of values.</summary>
	/// <param name="values">The values; at least one.</param>
	/// <returns>The smallest value that at least 95 percent of the values do not exceed.</returns>
	public static double P95(IEnumerable<double> values)
	{
		ArgumentNullException.ThrowIfNull(values);

		double[] sorted = [.. values.Order()];
		ArgumentOutOfRangeException.ThrowIfZero(sorted.Length);
		int rank = (int)Math.Ceiling(0.95 * sorted.Length);
		return sorted[Math.Clamp(rank, 1, sorted.Length) - 1];
	}

	/// <summary>Formats the statistics of a node as Markdown table rows: one per step, in milliseconds.</summary>
	/// <param name="platform">The platform name.</param>
	/// <param name="warmups">The warm-up samples (the first one is the cold session).</param>
	/// <param name="samples">The measured samples.</param>
	/// <returns>The rows, without a header.</returns>
	public static string FormatRows(string platform, IReadOnlyList<LiveSample> warmups, IReadOnlyList<LiveSample> samples)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(platform);
		ArgumentNullException.ThrowIfNull(warmups);
		ArgumentNullException.ThrowIfNull(samples);

		LiveSample? first = warmups.Count > 0 ? warmups[0] : null;
		StringBuilder rows = new();
		AppendRow(rows, platform, "connect", samples.Select(static sample => (TimeSpan?)sample.Connect), first?.Connect);
		AppendRow(rows, platform, "show (one command)", samples.Select(static sample => (TimeSpan?)sample.Show), first?.Show);
		AppendRow(rows, platform, "config enter", samples.Select(static sample => sample.ConfigEnter), first?.ConfigEnter);
		AppendRow(rows, platform, "config exit", samples.Select(static sample => sample.ConfigExit), first?.ConfigExit);
		AppendRow(rows, platform, "config enter + exit", samples.Select(static sample => sample.ConfigEnterAndExit), first?.ConfigEnterAndExit);
		AppendRow(rows, platform, "close", samples.Select(static sample => (TimeSpan?)sample.Close), first?.Close);
		return rows.ToString();
	}

	/// <summary>Gets the header of the table that <see cref="FormatRows"/> fills.</summary>
	/// <returns>The Markdown header.</returns>
	public static string TableHeader() =>
		"| platform | step | n | median ms | p95 ms | min ms | max ms | cold (first warm-up) ms |" + Environment.NewLine + "|---|---|---|---|---|---|---|---|" + Environment.NewLine;

	/// <summary>Describes the machine and the moment of a measurement, so a later run can be compared fairly.</summary>
	/// <returns>One line.</returns>
	public static string DescribeEnvironment()
	{
		string load = "n/a";
		try
		{
			load = File.ReadAllText("/proc/loadavg").Trim();
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			_ = ex;
		}

		return string.Create(
			CultureInfo.InvariantCulture,
			$"{DateTimeOffset.UtcNow:u}; {System.Runtime.InteropServices.RuntimeInformation.OSDescription}; .NET {System.Environment.Version}; {System.Environment.ProcessorCount} cores; loadavg(1/5/15 min, running/total, last pid) {load}");
	}

	/// <summary>Runs commands on a node, one session each, and records whether and how each answered with JSON, with the first lines of its output.</summary>
	/// <param name="factory">The session factory under test.</param>
	/// <param name="node">The node.</param>
	/// <param name="commands">The candidate commands: read-only.</param>
	/// <param name="keysOnlyPrefixes">Command prefixes whose output may hold secrets (a configuration dump): of these only the verdict and the top-level JSON property names are recorded.</param>
	/// <param name="cancellationToken">A token that abandons the probe.</param>
	/// <returns>A Markdown section, one block per command.</returns>
	public static async Task<string> ProbeJsonAsync(IDeviceSessionFactory factory, LiveNode node, IReadOnlyList<string> commands, IReadOnlyList<string>? keysOnlyPrefixes = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(factory);
		ArgumentNullException.ThrowIfNull(node);
		ArgumentNullException.ThrowIfNull(commands);

		StringBuilder section = new();
		foreach (string command in commands)
		{
			string output;
			bool raised = false;
			try
			{
				DeviceSession session = await factory.ConnectAsync(node.Connection, cancellationToken);
				await using (session)
				{
					CommandResult result = await session.SendCommandAsync(command, null, cancellationToken);
					output = result.Output;
				}
			}
			catch (Exception ex) when (ex is NetTillerException or TimeoutException or IOException)
			{
				output = $"{ex.GetType().Name}: {ex.Message}";
				raised = true;
			}

			bool keysOnly = keysOnlyPrefixes is not null && keysOnlyPrefixes.Any(prefix => command.StartsWith(prefix, StringComparison.Ordinal));
			_ = section.Append(FormatProbe($"{node.Name} (NetTiller session)", command, output, raised, keysOnly));
		}

		return section.ToString();
	}

	/// <summary>Formats one probe result: the verdict (valid JSON or not) and the first lines of the output.</summary>
	/// <param name="where">Where the command ran, for the heading.</param>
	/// <param name="command">The command.</param>
	/// <param name="output">What it printed (or the error text).</param>
	/// <param name="raised">Whether running it raised an error instead of printing.</param>
	/// <param name="keysOnly">Whether only the verdict and the top-level property names are recorded (output that may hold secrets).</param>
	/// <param name="standardError">What the command printed on standard error, shown after the output and kept out of the JSON verdict; <see langword="null"/> for none.</param>
	/// <returns>A Markdown block.</returns>
	public static string FormatProbe(string where, string command, string output, bool raised, bool keysOnly = false, string? standardError = null)
	{
		ArgumentNullException.ThrowIfNull(where);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(output);

		bool isJson = TryExtractJson(output, out string kind);
		string verdict = raised ? "the command raised an error" : isJson ? $"valid JSON ({kind}, {output.Trim().Length} characters)" : "output is NOT valid JSON";
		StringBuilder block = new();
		_ = block.AppendLine(CultureInfo.InvariantCulture, $"#### `{command}` on {where}").AppendLine().Append(CultureInfo.InvariantCulture, $"Result: **{verdict}**");
		if (keysOnly)
		{
			_ = block.AppendLine(CultureInfo.InvariantCulture, $"; the output may hold secrets, so only the top-level property names are recorded: {TopLevelKeys(output)}").AppendLine();
			return block.ToString();
		}

		_ = block.AppendLine(CultureInfo.InvariantCulture, $"; first {PROBE_LINES} lines of the output:").AppendLine().AppendLine("```text");
		foreach (string line in FirstLines(output))
		{
			_ = block.AppendLine(line);
		}

		if (!string.IsNullOrWhiteSpace(standardError))
		{
			_ = block.AppendLine("[standard error]");
			foreach (string line in FirstLines(standardError))
			{
				_ = block.AppendLine(line);
			}
		}

		_ = block.AppendLine("```").AppendLine();
		return block.ToString();
	}

	/// <summary>Writes (replaces) a report file in the report directory.</summary>
	/// <param name="fileName">The file name, for example <c>linux-perf.md</c>.</param>
	/// <param name="content">The Markdown.</param>
	/// <returns>The full path of the file.</returns>
	public static string WriteReport(string fileName, string content)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
		ArgumentNullException.ThrowIfNull(content);

		string? configured = System.Environment.GetEnvironmentVariable(REPORT_DIRECTORY_VARIABLE);
		string directory = string.IsNullOrWhiteSpace(configured) ? Path.Combine(AppContext.BaseDirectory, "live-report") : configured;
		_ = Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, fileName);
		File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		TestContext.Current.SendDiagnosticMessage($"Live measurement report written to {path}");
		return path;
	}

	private static bool TryExtractJson(string output, out string kind)
	{
		kind = string.Empty;
		int start = output.IndexOfAny(['{', '[']);
		int end = output.LastIndexOfAny(['}', ']']);
		if (start < 0 || end <= start)
		{
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(output.AsMemory(start, end - start + 1));
			kind = document.RootElement.ValueKind.ToString();
			return true;
		}
		catch (JsonException)
		{
			return false;
		}
	}

	private static string TopLevelKeys(string output)
	{
		int start = output.IndexOf('{', StringComparison.Ordinal);
		int end = output.LastIndexOf('}');
		if (start < 0 || end <= start)
		{
			return "(none)";
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(output.AsMemory(start, end - start + 1));
			return document.RootElement.ValueKind == JsonValueKind.Object ? string.Join(", ", document.RootElement.EnumerateObject().Select(static property => property.Name)) : "(not an object)";
		}
		catch (JsonException)
		{
			return "(not JSON)";
		}
	}

	private static IEnumerable<string> FirstLines(string output)
	{
		int taken = 0;
		foreach (string raw in output.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
		{
			if (taken >= PROBE_LINES)
			{
				yield break;
			}

			string line = raw.TrimEnd();
			yield return line.Length > PROBE_LINE_LENGTH ? line[..PROBE_LINE_LENGTH] + " ..." : line;
			taken++;
		}
	}

	private static void AppendRow(StringBuilder rows, string platform, string step, IEnumerable<TimeSpan?> values, TimeSpan? cold)
	{
		double[] milliseconds = [.. values.Where(static value => value is not null).Select(static value => value!.Value.TotalMilliseconds)];
		if (milliseconds.Length == 0)
		{
			_ = rows.AppendLine(CultureInfo.InvariantCulture, $"| {platform} | {step} | 0 | n/a | n/a | n/a | n/a | n/a |");
			return;
		}

		string coldText = cold is { } coldValue ? coldValue.TotalMilliseconds.ToString("F0", CultureInfo.InvariantCulture) : "n/a";
		_ = rows.AppendLine(CultureInfo.InvariantCulture, $"| {platform} | {step} | {milliseconds.Length} | {Median(milliseconds):F0} | {P95(milliseconds):F0} | {milliseconds.Min():F0} | {milliseconds.Max():F0} | {coldText} |");
	}
}
