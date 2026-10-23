// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Live;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The latency of opening a session, running the first command, and closing it, for every platform family that has a scripted device: measured on the real clock, and traced wait by wait on the fake clock.
/// </summary>
/// <remarks>
/// <para>
/// These are measurements, not checks, so they are <em>explicit</em> tests: a normal run, including CI, lists them as not run. Run them on request with the explicit switch of the test runner, for example
/// <c>dotnet test --project test/nettiller/Core/NetTiller.Core.Tests.csproj -c Release --filter-trait "Category=Perf" --explicit only</c>, and read the report files under <c>NETTILLER_LIVE_REPORT_DIR</c> (see
/// <see cref="LiveMeasurement"/>).
/// </para>
/// <para>
/// The device is the scripted device of the platform (the same simulators the driver tests use). On the real clock the session measures with <see cref="TimeProvider.System"/> and a wait of the script lasts as long
/// as the fake clock of the script advanced (<see cref="WallClockTransport"/>), so the numbers are the time of the waits of the engine plus its own work, without a network and without a device that is slow.
/// They are meant to be compared with a later run on the same machine under a similar load; the load average is recorded with every platform.
/// </para>
/// </remarks>
[Trait("Category", "Slow")]
[Trait("Category", "Perf")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionSetupLatencyTests
{
	private const int WARMUPS = 1;

	private const int RUNS = 5;

	private const int TIMEOUT_MILLISECONDS = 600_000;

	/// <summary>
	/// Measures, for every platform, the time to open a session, to run the first command, to enter and leave the configuration mode, and to close the session, on the real clock: one warm-up session, then five measured ones per platform.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS, Explicit = true)]
	public async Task Sessions_ByPlatform_AreMeasuredOnTheRealClock()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		StringBuilder rows = new();

		// Act
		foreach (LatencyDevice device in SetupLatencyDevices.All)
		{
			double loadBefore = LoadAverage();
			List<double> opens = [];
			List<double> commands = [];
			List<double> enters = [];
			List<double> exits = [];
			List<double> closes = [];
			for (int run = 0; run < WARMUPS + RUNS; run++)
			{
				ManualTimeProvider script = new();
				WallClockTransport transport = device.Play(script, sleep: true);
				long started = Stopwatch.GetTimestamp();
				DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(device.Id, TimeProvider.System), cancellationToken);
				long opened = Stopwatch.GetTimestamp();
				_ = await session.SendCommandAsync(device.Command, null, cancellationToken);
				long commanded = Stopwatch.GetTimestamp();
				long entered = commanded;
				long left = commanded;
				if (device.HasConfigMode)
				{
					_ = await session.EnterConfigModeAsync(null, cancellationToken);
					entered = Stopwatch.GetTimestamp();
					_ = await session.ExitConfigModeAsync(cancellationToken);
					left = Stopwatch.GetTimestamp();
				}

				await session.DisposeAsync();
				long closed = Stopwatch.GetTimestamp();
				if (run >= WARMUPS)
				{
					opens.Add(Stopwatch.GetElapsedTime(started, opened).TotalMilliseconds);
					commands.Add(Stopwatch.GetElapsedTime(opened, commanded).TotalMilliseconds);
					enters.Add(Stopwatch.GetElapsedTime(commanded, entered).TotalMilliseconds);
					exits.Add(Stopwatch.GetElapsedTime(entered, left).TotalMilliseconds);
					closes.Add(Stopwatch.GetElapsedTime(left, closed).TotalMilliseconds);
				}
			}

			string config = device.HasConfigMode ? string.Create(CultureInfo.InvariantCulture, $"{LiveMeasurement.Median(enters):0} | {LiveMeasurement.Median(exits):0}") : "- | -";
			_ = rows.AppendLine(CultureInfo.InvariantCulture, $"| {device.Id} | {RUNS} | {LiveMeasurement.Median(opens):0} | {opens.Min():0}-{opens.Max():0} | {LiveMeasurement.Median(commands):0} | {config} | {LiveMeasurement.Median(closes):0} | {loadBefore:0.0} / {LoadAverage():0.0} |");
		}

		// Assert
		string report = $"# Session setup latency on the real clock{Environment.NewLine}{Environment.NewLine}{LiveMeasurement.DescribeEnvironment()}{Environment.NewLine}{Environment.NewLine}"
			+ $"| platform | runs | open ms (median) | open ms (min-max) | first command ms (median) | config enter ms (median) | config exit ms (median) | close ms (median) | load average before / after |{Environment.NewLine}|---|---|---|---|---|---|---|---|---|{Environment.NewLine}{rows}";
		string path = LiveMeasurement.WriteReport("session-setup-latency.md", report);
		Assert.True(File.Exists(path));
	}

	/// <summary>
	/// Traces, for every platform, every write, read and wait of opening a session, running the first command, entering and leaving the configuration mode, and closing it on the fake clock, with the time each phase took and the number of quiet windows in it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS, Explicit = true)]
	public async Task Waits_ByPlatform_AreTracedOnTheFakeClock()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		StringBuilder summary = new();
		StringBuilder traces = new();

		// Act
		foreach (LatencyDevice device in SetupLatencyDevices.All)
		{
			ManualTimeProvider script = new();
			WallClockTransport transport = device.Play(script, sleep: false);
			DeviceSession session = await DeviceSession.CreateAsync(transport, SetupLatencyDevices.Options(device.Id, script), cancellationToken);
			TimeSpan opened = script.Elapsed;
			int openEvents = transport.Events.Count;
			_ = await session.SendCommandAsync(device.Command, null, cancellationToken);
			TimeSpan commanded = script.Elapsed;
			int commandEvents = transport.Events.Count;
			TimeSpan entered = commanded;
			TimeSpan left = commanded;
			int enterEvents = commandEvents;
			int configEvents = commandEvents;
			if (device.HasConfigMode)
			{
				_ = await session.EnterConfigModeAsync(null, cancellationToken);
				entered = script.Elapsed;
				enterEvents = transport.Events.Count;
				_ = await session.ExitConfigModeAsync(cancellationToken);
				left = script.Elapsed;
				configEvents = transport.Events.Count;
			}

			await session.DisposeAsync();
			TimeSpan closed = script.Elapsed;

			_ = summary.AppendLine(CultureInfo.InvariantCulture, $"| {device.DeviceType} | {opened.TotalMilliseconds:0} | {Windows(transport.Events.Take(openEvents))} | {(commanded - opened).TotalMilliseconds:0} | {(entered - commanded).TotalMilliseconds:0} | {(left - entered).TotalMilliseconds:0} | {Windows(transport.Events.Skip(commandEvents).Take(configEvents - commandEvents))} | {(closed - left).TotalMilliseconds:0} | {Windows(transport.Events.Skip(configEvents))} |");
			_ = traces.AppendLine(CultureInfo.InvariantCulture, $"## {device.DeviceType}{Environment.NewLine}{Environment.NewLine}```");
			for (int index = 0; index < transport.Events.Count; index++)
			{
				if (index == openEvents)
				{
					_ = traces.AppendLine("--- first command");
				}

				if (index == commandEvents && device.HasConfigMode)
				{
					_ = traces.AppendLine("--- enter configuration mode");
				}

				if (index == enterEvents && device.HasConfigMode)
				{
					_ = traces.AppendLine("--- leave configuration mode");
				}

				if (index == configEvents)
				{
					_ = traces.AppendLine("--- close");
				}

				_ = traces.AppendLine(transport.Events[index]);
			}

			_ = traces.AppendLine(CultureInfo.InvariantCulture, $"```{Environment.NewLine}");
		}

		// Assert
		string report = $"# Session setup waits on the fake clock{Environment.NewLine}{Environment.NewLine}"
			+ $"| platform | open ms | quiet windows in open | first command ms | config enter ms | config exit ms | quiet windows in config | close ms | quiet windows in close |{Environment.NewLine}|---|---|---|---|---|---|---|---|---|{Environment.NewLine}{summary}{Environment.NewLine}{traces}";
		string path = LiveMeasurement.WriteReport("session-setup-waits.md", report);
		Assert.True(File.Exists(path));
	}

	private static int Windows(IEnumerable<string> events) =>
		events.Count(static line => line.Contains(" wait ", StringComparison.Ordinal) && line.Contains("-> False", StringComparison.Ordinal));

	private static double LoadAverage()
	{
		try
		{
			return double.Parse(File.ReadAllText("/proc/loadavg").Split(' ')[0], CultureInfo.InvariantCulture);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
		{
			_ = ex;
			return double.NaN;
		}
	}
}
