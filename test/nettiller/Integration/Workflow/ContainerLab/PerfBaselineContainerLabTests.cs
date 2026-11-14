// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared steps of the router performance baselines and native-JSON probes: time the life of a session on a real router, and ask it for JSON in every way worth trying.
/// </summary>
/// <remarks>
/// The measurements are written to the report directory of <see cref="LiveMeasurement"/> (<c>NETTILLER_LIVE_REPORT_DIR</c>). The classes that use them are <em>explicit</em> tests: they never run unless asked for,
/// for example <c>--filter-trait "Category=Perf" --explicit only</c>, so CI neither deploys their labs nor spends their minutes.
/// </remarks>
internal static class RouterPerf
{
	private const int WARMUPS = 2;

	private const int RUNS = 20;

	/// <summary>Times 20 sessions (after two warm-up sessions) on a router and writes the table.</summary>
	/// <param name="platform">The platform name for the report.</param>
	/// <param name="node">The router.</param>
	/// <param name="image">What ran, for the report.</param>
	/// <param name="cancellationToken">A token that abandons the measurement.</param>
	/// <returns>The path of the report.</returns>
	public static async Task<string> MeasureAsync(string platform, LiveNode node, string image, CancellationToken cancellationToken)
	{
		// Arrange
		using LiveClient live = LiveClient.Create(node);

		// Act
		(IReadOnlyList<LiveSample> warmups, IReadOnlyList<LiveSample> samples) = await LiveMeasurement.MeasureManyAsync(live.Factory, node, WARMUPS, RUNS, cancellationToken).ConfigureAwait(false);
		string report = $"# {platform} session timing{Environment.NewLine}{Environment.NewLine}Node: {image}; {LiveMeasurement.DescribeEnvironment()}{Environment.NewLine}{Environment.NewLine}"
			+ LiveMeasurement.TableHeader()
			+ LiveMeasurement.FormatRows(platform, warmups, samples);
		string path = LiveMeasurement.WriteReport($"{platform}-perf.md", report);

		// Assert
		Assert.Equal(RUNS, samples.Count);
		Assert.True(samples.Max(static sample => sample.Connect) < TimeSpan.FromSeconds(60), "A connect took 60 s or more.");
		Assert.True(samples.Max(static sample => sample.Close) < TimeSpan.FromSeconds(60), "A close took 60 s or more.");
		return path;
	}

	/// <summary>Asks a router for JSON through a NetTiller session with each candidate command, and through <c>containerlab exec</c> inside the node with each control command, and writes both.</summary>
	/// <param name="platform">The platform name for the report.</param>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="nodeName">The node name inside the lab.</param>
	/// <param name="node">The router.</param>
	/// <param name="sessionCommands">Commands typed into the NetTiller session.</param>
	/// <param name="execCommands">Commands run inside the node with <c>containerlab exec</c> (the router's own tools, outside the CLI the driver talks to).</param>
	/// <param name="keysOnlyPrefixes">Command prefixes whose output may hold secrets.</param>
	/// <param name="image">What ran, for the report.</param>
	/// <param name="cancellationToken">A token that abandons the probe.</param>
	/// <returns>The path of the report.</returns>
	public static async Task<string> ProbeAsync(
		string platform,
		DeployedContainerLab lab,
		string nodeName,
		LiveNode node,
		IReadOnlyList<string> sessionCommands,
		IReadOnlyList<string> execCommands,
		IReadOnlyList<string> keysOnlyPrefixes,
		string image,
		CancellationToken cancellationToken)
	{
		// Arrange
		using LiveClient live = LiveClient.Create(node);

		// Act
		string session = await LiveMeasurement.ProbeJsonAsync(live.Factory, node, sessionCommands, keysOnlyPrefixes, cancellationToken).ConfigureAwait(false);
		StringBuilder exec = new();
		foreach (string command in execCommands)
		{
			ContainerLabExecResult result = await lab.ExecAsync(nodeName, command, cancellationToken).ConfigureAwait(false);
			bool keysOnly = keysOnlyPrefixes.Any(prefix => command.StartsWith(prefix, StringComparison.Ordinal));
			_ = exec.Append(LiveMeasurement.FormatProbe($"{nodeName} (containerlab exec, exit code {result.ExitCode})", command, result.Stdout, raised: false, keysOnly, result.Stderr));
		}

		string report = $"# {platform} native-JSON probe{Environment.NewLine}{Environment.NewLine}Node: {image}; {LiveMeasurement.DescribeEnvironment()}{Environment.NewLine}{Environment.NewLine}"
			+ $"## Through a NetTiller session (what a driver can type){Environment.NewLine}{Environment.NewLine}{session}"
			+ $"## Through containerlab exec (the router's own tools){Environment.NewLine}{Environment.NewLine}{exec}";
		string path = LiveMeasurement.WriteReport($"{platform}-json.md", report);

		// Assert
		Assert.True(File.Exists(path), $"The report {path} was not written.");
		return path;
	}
}

/// <summary>
/// The FRRouting performance baseline and native-JSON probe, on a real FRR node (<c>vtysh</c> as the login shell).
/// </summary>
/// <param name="labFixture">The lab: one FRR node.</param>
[Trait("Category", "ContainerLab")]
[Trait("Category", "Slow")]
[Trait("Category", "Perf")]
[Trait("Lab", "Frr")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrPerfBaselineContainerLabTests(FrrPerfLab labFixture) : IClassFixture<FrrPerfLab>
{
	private static readonly string[] _sessionCommands = ["show ip route json", "show interface json", "show ip route summary json", "show version json", "show ip route | json"];

	private static readonly string[] _execCommands = ["vtysh -c \"show ip route json\"", "vtysh -c \"show interface json\"", "ip -j addr", "ip -j route"];

	private LiveNode Node(DeployedContainerLab lab)
	{
		NetTillerOptions options = ClabLabs.FrrDeviceOptions(lab, FrrPerfLab.NODE, labFixture.Password);
		return LiveNode.ForLabRouter("frr", options.Host!, options.Port ?? ClabLabs.FRR_SSH_PORT, ClabLabs.FRR_DEVICE_TYPE, ClabLabs.FRR_USER, labFixture.Password, "show version");
	}

	/// <summary>Measures connect, one show command, entering and leaving configuration mode and close over 20 sessions on a real FRR node.</summary>
	[Fact(Explicit = true)]
	public async Task Sessions_ConnectShowConfigClose_MeasuredOver20Runs()
	{
		// Arrange
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act
		string report = await RouterPerf.MeasureAsync("frr", Node(lab), ClabLabs.FRR_IMAGE, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(report));
	}

	/// <summary>Records which commands make a real FRR node answer in JSON.</summary>
	[Fact(Explicit = true)]
	public async Task NativeJson_VtyshAndLinuxTools_AreProbed()
	{
		// Arrange
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act
		string report = await RouterPerf.ProbeAsync("frr", lab, FrrPerfLab.NODE, Node(lab), _sessionCommands, _execCommands, [], ClabLabs.FRR_IMAGE, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(report));
	}
}

/// <summary>
/// The Nokia SR Linux performance baseline and native-JSON probe, on a real SR Linux node.
/// </summary>
/// <param name="labFixture">The lab: one SR Linux node.</param>
[Trait("Category", "ContainerLab")]
[Trait("Category", "Slow")]
[Trait("Category", "Perf")]
[Trait("Lab", "SrLinux")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SrlPerfBaselineContainerLabTests(SrlPerfLab labFixture) : IClassFixture<SrlPerfLab>
{
	private static readonly string[] _sessionCommands =
	[
		"show version | as json",
		"info from state /system information version | as json",
		"show interface brief | as json",
		"info from state /interface mgmt0 oper-state | as json",
		"show network-instance default route-table ipv4-unicast summary | as json",
		"show version | json",
	];

	private static readonly string[] _execCommands = ["sr_cli \"show version | as json\"", "sr_cli \"info from state /system information version | as json\"", "sr_cli \"show interface brief | as json\""];

	private static LiveNode Node(DeployedContainerLab lab)
	{
		NetTillerOptions options = ClabLabs.SrlDeviceOptions(lab, SrlPerfLab.NODE);
		return LiveNode.ForLabRouter("nokia_srl", options.Host!, options.Port ?? ClabLabs.SRL_SSH_PORT, ClabLabs.SRL_DEVICE_TYPE, ClabLabs.SRL_USER, ClabLabs.SRL_PASSWORD, "show version");
	}

	/// <summary>Measures connect, one show command, entering and leaving configuration mode and close over 20 sessions on a real SR Linux node.</summary>
	[Fact(Explicit = true)]
	public async Task Sessions_ConnectShowConfigClose_MeasuredOver20Runs()
	{
		// Arrange
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act
		string report = await RouterPerf.MeasureAsync("nokia_srl", Node(lab), ClabLabs.SRL_IMAGE, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(report));
	}

	/// <summary>Records which commands make a real SR Linux node answer in JSON (<c>| as json</c> and its relatives).</summary>
	[Fact(Explicit = true)]
	public async Task NativeJson_AsJsonPipe_IsProbed()
	{
		// Arrange
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act
		string report = await RouterPerf.ProbeAsync("nokia_srl", lab, SrlPerfLab.NODE, Node(lab), _sessionCommands, _execCommands, [], ClabLabs.SRL_IMAGE, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(report));
	}
}

/// <summary>
/// The VyOS performance baseline and native-JSON probe, on a real VyOS node.
/// </summary>
/// <param name="labFixture">The lab: one VyOS node.</param>
[Trait("Category", "ContainerLab")]
[Trait("Category", "Slow")]
[Trait("Category", "Perf")]
[Trait("Lab", "VyOS")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosPerfBaselineContainerLabTests(VyosPerfLab labFixture) : IClassFixture<VyosPerfLab>
{
	// A configuration dump can hold password hashes and keys: of these only the property names are recorded.
	private static readonly string[] _keysOnly = ["show configuration", "vtysh -c \"show running-config", "cli-shell-api"];

	private static readonly string[] _sessionCommands =
	[
		"show version | json",
		"show version json",
		"show interfaces | json",
		"show interfaces json",
		"show interfaces ethernet eth0 | json",
		"show ip route json",
		"show ip route | json",
		"show configuration json",
	];

	private static readonly string[] _execCommands = ["vtysh -c \"show ip route json\"", "vtysh -c \"show interface json\"", "ip -j addr"];

	private static LiveNode Node(DeployedContainerLab lab)
	{
		NetTillerOptions options = ClabLabs.VyosDeviceOptions(lab, VyosPerfLab.NODE);
		return LiveNode.ForLabRouter("vyos", options.Host!, options.Port ?? ClabLabs.VYOS_SSH_PORT, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_USER, ClabLabs.VYOS_PASSWORD, "show version");
	}

	/// <summary>Measures connect, one show command, entering and leaving configuration mode and close over 20 sessions on a real VyOS node.</summary>
	[Fact(Explicit = true)]
	public async Task Sessions_ConnectShowConfigClose_MeasuredOver20Runs()
	{
		// Arrange
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act
		string report = await RouterPerf.MeasureAsync("vyos", Node(lab), ClabLabs.DEFAULT_VYOS_IMAGE, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(report));
	}

	/// <summary>Records which commands make a real VyOS node answer in JSON.</summary>
	[Fact(Explicit = true)]
	public async Task NativeJson_OperationalModeAndVtysh_AreProbed()
	{
		// Arrange
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act
		string report = await RouterPerf.ProbeAsync("vyos", lab, VyosPerfLab.NODE, Node(lab), _sessionCommands, _execCommands, _keysOnly, ClabLabs.DEFAULT_VYOS_IMAGE, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(report));
	}
}
