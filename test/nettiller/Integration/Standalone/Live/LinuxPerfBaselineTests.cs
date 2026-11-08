// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The performance baseline (S-C) and the native-JSON probe (S-D) of the Linux platform: how long a real sshd needs for each step of a session, and whether the host can answer in JSON.
/// </summary>
/// <remarks>
/// <para>
/// These are measurements, not checks, so they are <em>explicit</em> tests: a normal run, including CI, lists them as not run. Run them on request with the explicit switch of the test runner, for example
/// <c>dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj -c Release --filter-trait "Category=Perf" --explicit only</c>, and read the report files under <c>NETTILLER_LIVE_REPORT_DIR</c> (see <see cref="LiveMeasurement"/>).
/// </para>
/// <para>
/// The tests assert only an order of magnitude (a step that takes 30 s or more is a failure, not a measurement). The numbers are meant to be compared with a later run of the same class, on the same machine and under a similar load.
/// </para>
/// </remarks>
/// <param name="fixture">The shared SSH server.</param>
[Trait("Category", "Docker")]
[Trait("Category", "Slow")]
[Trait("Category", "Perf")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxPerfBaselineTests(SshTargetFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 600_000;

	private const int WARMUPS = 2;

	private const int RUNS = 20;

	private static readonly string[] _jsonCandidates =
	[
		"ip -j addr",
		"ip -j route",
		"ip -json link",
		"ip -V",
		"cat /etc/os-release",
	];

	/// <summary>
	/// Measures connect, one show command, entering and leaving configuration mode (privilege elevation with <c>sudo -s</c>) and close over 20 sessions on a real sshd, after two warm-up sessions.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS, Explicit = true)]
	public async Task Sessions_ConnectShowConfigClose_MeasuredOver20Runs()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync(writes: true);
		Assert.SkipWhen(target.Secret is null, "The target has no sudo secret, so a Linux session has no configuration mode to measure.");
		using LiveClient live = LiveClient.Create(target, withSecret: true);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Act
		(IReadOnlyList<LiveSample> warmups, IReadOnlyList<LiveSample> samples) = await LiveMeasurement.MeasureManyAsync(live.Factory, live.Node, WARMUPS, RUNS, cancellationToken);

		// Assert
		string report = $"# Linux sshd session timing{Environment.NewLine}{Environment.NewLine}Target: {target.Description}; {LiveMeasurement.DescribeEnvironment()}{Environment.NewLine}{Environment.NewLine}"
			+ LiveMeasurement.TableHeader()
			+ LiveMeasurement.FormatRows("linux", warmups, samples);
		_ = LiveMeasurement.WriteReport("linux-perf.md", report);
		Assert.Equal(RUNS, samples.Count);
		Assert.True(samples.Max(static sample => sample.Connect) < TimeSpan.FromSeconds(30), "A connect took 30 s or more.");
		Assert.True(samples.Max(static sample => sample.Close) < TimeSpan.FromSeconds(30), "A close took 30 s or more.");
	}

	/// <summary>
	/// Records which commands make a Linux host answer in JSON and the first lines of what each prints. The container is Alpine, whose <c>ip</c> is the BusyBox applet: what it answers is the finding.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS, Explicit = true)]
	public async Task NativeJson_IpCommands_AreProbed()
	{
		// Arrange
		SshTarget target = await fixture.RequireAsync();
		using LiveClient live = LiveClient.Create(target);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Act
		string section = await LiveMeasurement.ProbeJsonAsync(live.Factory, live.Node, _jsonCandidates, cancellationToken: cancellationToken);

		// Assert
		string report = $"# Linux native-JSON probe{Environment.NewLine}{Environment.NewLine}Target: {target.Description}; {LiveMeasurement.DescribeEnvironment()}{Environment.NewLine}{Environment.NewLine}{section}";
		string path = LiveMeasurement.WriteReport("linux-json.md", report);
		Assert.True(File.Exists(path));
	}
}
