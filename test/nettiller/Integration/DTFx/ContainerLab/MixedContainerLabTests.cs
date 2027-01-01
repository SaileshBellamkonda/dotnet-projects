// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The mixed-NOS tests (Part M): the real Fleet, Config, Device and Port/Down orchestrations against ONE lab of Nokia SR Linux, FRRouting, two Linux hosts and (when its image can be had) VyOS (<see cref="MixedLab"/>), driven
/// through ONE worker host that holds one credential domain per credential set. Each fleet target names its own host, port, device type and service key, so a single orchestration run reaches four different drivers.
/// </summary>
/// <remarks>
/// <para>
/// This is a PARTIAL class: the tests of one lab share one deployment, so a new mixed-lab test is added as another part of this class rather than as a new class with a lab of its own. The parts: this file (the lab
/// record and addressing checks, the shared helpers, the reachability tests and the mixed command run), <c>MixedContainerLabTests.Backup.cs</c> (the fleet backup), <c>MixedContainerLabTests.Push.cs</c> (the per-vendor fleet pushes),
/// <c>MixedContainerLabTests.Link.cs</c> (cross-vendor link cause and effect), <c>MixedContainerLabTests.Bgp.cs</c> (BGP convergence and rollback), <c>MixedContainerLabTests.Traffic.cs</c> (the traffic
/// check over static routes) and <c>MixedContainerLabTests.Changes.cs</c>, the per-vendor changes (<see cref="VendorChange"/>) that the backup and push tests use. The link and traffic tests drive the test-only parent <see cref="LinkFaultOrchestration"/>,
/// and the helpers of the links, the oracles and the addressing are <c>MixedLinks</c> and <c>MixedAddressing</c>.
/// </para>
/// <para>
/// The devices are shared and the tests run one after another, so each test puts back what it changed and asserts that it did (an oracle read of the device itself, not a NetTiller read, shows the change gone). Waits
/// are polls on a device or on an orchestration's history; there is no sleep. The host's secrecy scan covers the passwords of every domain except VyOS's (its fixed <c>admin</c> is part of ordinary output), so the VyOS
/// tests look for their own distinctive secrets by hand.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Mixed")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class MixedContainerLabTests(MixedLab labFixture) : IClassFixture<MixedLab>
{
	private const string PROBE_ACTIVITY = "NetTiller/Connection/Test";

	private static readonly DeviceRetryPolicyV2 _singleAttempt = new() { MaxAttempts = 1 };

	private static readonly Regex _sha256 = new("^[0-9A-F]{64}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

	/// <summary>Records the VyOS image and the cost of the lab (deploy, class setup), for the run log and the CI-cost note.</summary>
	[Fact]
	public async Task Lab_RecordsTheImageThatRanAndWhatTheDeployCost()
	{
		DeployedContainerLab lab = await labFixture.RequireAsync();

		Note($"Mixed lab {lab.ResolvedLabName}: nodes [{string.Join(", ", labFixture.NodeNames)}]; image resolution and deploy {labFixture.DeployDuration.TotalSeconds:F1} s (includes any wait for the deploy lock); class setup (SSH waits, seeding, host keys, addressing) {labFixture.PrepareDuration.TotalSeconds:F1} s.");
		Note(labFixture.HasVyos ? $"VyOS image: {labFixture.VyosImageDescription}" : $"No VyOS node: {labFixture.VyosUnavailableReason}");
		Assert.Equal(labFixture.HasVyos, labFixture.NodeNames.Contains(MixedLab.VYOS));
		Assert.Equal(labFixture.HasVyos, !string.IsNullOrWhiteSpace(labFixture.VyosImageDescription));
	}

	/// <summary>
	/// The class setup addressed the links as documented: from the node on one side of each link the address of the node on the other side answers a ping (so the interface names, the subinterface and network-instance
	/// of SR Linux, FRR's interface addresses and VyOS's all took effect), and each node's own configuration holds its loopback address.
	/// </summary>
	[Fact]
	public async Task Lab_EveryLinkIsAddressedAsDocumentedAndAnswersAPingFromTheOtherSide()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();

		// Act / Assert: the Linux hosts and FRR ping across their links (a ping is the cheapest check that the router on the other side has the address up).
		// Three echoes, one reply is enough: the first packet to a node that has just started can be lost.
		foreach (MixedLink link in labFixture.ActiveLinks)
		{
			foreach ((MixedPort from, MixedPort to) in ((MixedPort, MixedPort)[])[(link.A, link.B), (link.B, link.A)])
			{
				if (from.Node is not (MixedLab.H1 or MixedLab.H2 or MixedLab.FRR))
				{
					continue;
				}

				ContainerLabExecResult ping = await FleetLabs.ShellAsync(lab, from.Node, $"ping -c 3 -W 2 {to.Address}", cancellationToken);
				Assert.True(ping.ExitCode == 0, $"{from.Node} ({from.Address}) cannot ping {to.Node} ({to.Address}) across {link.Name}: {ping.Stdout}{ping.Stderr}");
			}
		}

		string srl = await MixedAddressing.SrlRunAsync(lab, MixedLab.SRL, "info from running / interface lo0", cancellationToken);
		string frr = await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", cancellationToken);
		Assert.Contains($"{MixedLab.Node(MixedLab.SRL).Loopback}/32", srl, StringComparison.Ordinal);
		Assert.Contains($"ip address {MixedLab.Node(MixedLab.FRR).Loopback}/32", frr, StringComparison.Ordinal);
		if (labFixture.HasVyos)
		{
			string vyos = await MixedAddressing.VyosOpAsync(lab, MixedLab.VYOS, "show configuration commands", cancellationToken);
			Assert.Contains($"interfaces loopback lo address '{MixedLab.Node(MixedLab.VYOS).Loopback}/32'", vyos, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// The FRR image runs only <c>zebra</c>, <c>staticd</c> and <c>mgmtd</c>: <see cref="MixedAddressing.EnableFrrDaemonAsync"/> starts <c>bgpd</c> beside them without a restart (the addresses stay), after which <c>vtysh</c>
	/// accepts <c>router bgp</c>; the test removes it again and the running configuration is the one it started from.
	/// </summary>
	[Fact]
	public async Task Lab_EnablingTheFrrBgpDaemon_LetsVtyshConfigureBgpAndKeepsTheAddresses()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		string before = await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", cancellationToken);

		try
		{
			// Act
			await MixedAddressing.EnableFrrDaemonAsync(lab, MixedLab.FRR, "bgpd", cancellationToken);
			_ = await MixedAddressing.FrrConfigAsync(lab, MixedLab.FRR, [$"router bgp {MixedLab.Node(MixedLab.FRR).AutonomousSystem}", "bgp router-id 10.255.0.3"], cancellationToken);
			string during = await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", cancellationToken);

			// Assert
			Assert.Contains($"router bgp {MixedLab.Node(MixedLab.FRR).AutonomousSystem}", during, StringComparison.Ordinal);
			Assert.Contains("ip address 10.0.23.2/30", during, StringComparison.Ordinal);
		}
		finally
		{
			_ = await MixedAddressing.FrrConfigAsync(lab, MixedLab.FRR, [$"no router bgp {MixedLab.Node(MixedLab.FRR).AutonomousSystem}"], CancellationToken.None);
		}

		Assert.Equal(before, await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", cancellationToken));
	}

	#region Reachability and the domain negatives

	/// <summary>
	/// <c>Device/WaitUntilReachable</c> for every node of the mixed lab through one host: each login uses the node's OWN driver and credential domain, and what the probe reports is that node's identity: its device
	/// type, its own prompt (<c>A:admin@srl#</c>, <c>frr#</c>, <c>admin@vyos:~$</c>, <c>h1:/config#</c>), its SSH server banner, and the SHA-256 fingerprint of its own ed25519 host key (read inside the node, so a request
	/// routed to the wrong endpoint could not match). Each run is one probe and no retry timer.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_EveryNodeOfTheMixedLab_LogsInWithItsOwnDriverAndReportsItsOwnIdentity()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		List<DeviceTargetV2> targets = labFixture.MixedTargets(lab);

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		IReadOnlyList<ProbeRun> runs = await WaitAllAsync(host, [.. targets.Select(static target => (target, new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(3) }))], cancellationToken);
		TimeSpan elapsed = stopwatch.Elapsed;

		// Assert
		Note($"Reachability of {targets.Count} nodes, started together: {elapsed.TotalSeconds:F1} s ({string.Join(", ", runs.Select(static run => $"{run.Target.Name} {run.Probe.Duration.TotalSeconds:F1} s"))}).");
		Assert.Equal(targets.Select(static target => target.Name), runs.Select(static run => run.Target.Name));
		foreach (ProbeRun run in runs)
		{
			string node = run.Target.Name;
			DeviceProbeResultV2 probe = run.Probe;
			Assert.True(probe.Connected, $"{node}: {probe.ErrorCode}: {probe.Error}");
			Assert.Null(probe.ErrorCode);
			Assert.Equal(MixedLab.Node(node).DeviceType, probe.DeviceType);
			Assert.Equal(run.Target.Host, probe.Host);
			Assert.Equal(run.Target.Port, probe.Port);
			Assert.Contains(node, probe.Prompt, StringComparison.Ordinal);
			Assert.StartsWith("SSH-2.0-", probe.ServerVersion, StringComparison.Ordinal);
			Assert.Equal(node == MixedLab.VYOS ? "rsa-sha2-512" : "ecdsa-sha2-nistp256", probe.HostKeyName);
			Assert.Equal(labFixture.HostKey(node)["SHA256:".Length..], probe.HostKeyFingerprintSha256);
			Assert.Equal(1, run.History.Scheduled(PROBE_ACTIVITY));
			Assert.Equal(0, run.History.Count(ClabHistory.TIMER_CREATED));
		}

		// The prompts are four different shapes: the drivers really did talk to four different devices.
		Assert.Equal(targets.Count, runs.Select(static run => run.Probe.Prompt).Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// A request that names the WRONG service key reaches the node but not its login: the credential domain of another device is refused, with <c>AuthFailed</c>, at once. <c>AuthFailed</c> is non-retriable, so the
	/// wait ends after ONE probe with no timer although it was allowed 60 s. (FRR, a Linux host and VyOS are the targets; SR Linux's shared <c>admin</c> is not hammered with bad passwords. The router domains accept
	/// any host key here: with a pin on them the same mistake would end earlier, as <c>HostKeyRejected</c>, which the next test covers.) The probe carries the failure data of the library: category
	/// <c>AuthenticationFailed</c>, not retriable.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_WrongServiceKey_FailsWithAuthFailedAtOnce()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		List<(string Node, string WrongKey)> mistakes = [(MixedLab.FRR, MixedLab.SRL_KEY), (MixedLab.H1, MixedLab.FRR_KEY)];
		if (labFixture.HasVyos)
		{
			mistakes.Add((MixedLab.VYOS, MixedLab.FRR_KEY));
		}

		(DeviceTargetV2, DeviceWaitInputV2)[] inputs = [.. mistakes.Select(mistake =>
		{
			DeviceTargetV2 target = MixedLab.Target(lab, mistake.Node) with { ServiceKey = mistake.WrongKey };
			return (target, new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(5) });
		})];

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		IReadOnlyList<ProbeRun> runs = await WaitAllAsync(host, inputs, cancellationToken);
		TimeSpan elapsed = stopwatch.Elapsed;

		// Assert
		Note($"Wrong service key on {runs.Count} nodes: {elapsed.TotalSeconds:F1} s ({string.Join(", ", runs.Select(static run => $"{run.Target.Name} via '{run.Target.ServiceKey}' {run.Probe.ErrorCode} in {run.Probe.Duration.TotalSeconds:F1} s"))}).");
		Assert.True(elapsed < TimeSpan.FromSeconds(30), $"A non-retriable failure must not wait: {runs.Count} attempts took {elapsed.TotalSeconds:F1} s of the 60 s allowed.");
		foreach (ProbeRun run in runs)
		{
			Assert.False(run.Probe.Connected);
			Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Probe.ErrorCode);
			Assert.True(NetTillerFailure.IsNonRetriableCode(run.Probe.ErrorCode));
			Assert.Equal(DeviceFailureKind.AuthenticationFailed, run.Probe.FailureKind);
			Assert.False(run.Probe.IsRetriable);
			Assert.Equal(1, run.History.Scheduled(PROBE_ACTIVITY));
			Assert.Equal(0, run.History.Count(ClabHistory.TIMER_CREATED));
		}
	}

	/// <summary>
	/// With <c>Strict</c> host key pins on EVERY domain (<c>host:port</c>, each router's ed25519 key as read inside it) all nodes are still reachable, which proves the pins match what SSH.NET negotiates with all three
	/// router images, and the same wrong-service-key mistake is now stopped one step earlier: the other domain has no pin for that endpoint, so the request ends as <c>HostKeyRejected</c> before any password is sent.
	/// Non-retriable (the probe's category is <c>HostKeyRejected</c>), one probe, no timer.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_WithStrictPinsOnEveryDomain_ReachesEveryNodeAndRefusesAnotherDomainsRequest()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, pinRouters: true, cancellationToken: cancellationToken);
		List<DeviceTargetV2> targets = labFixture.MixedTargets(lab);

		// Act
		IReadOnlyList<ProbeRun> reachable = await WaitAllAsync(host, [.. targets.Select(static target => (target, new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(3) }))], cancellationToken);
		(string Node, string WrongKey)[] mistakes = [(MixedLab.SRL, MixedLab.FRR_KEY), (MixedLab.FRR, MixedLab.LINUX_KEY), (MixedLab.H2, MixedLab.SRL_KEY)];
		IReadOnlyList<ProbeRun> refused = await WaitAllAsync(
			host,
			[.. mistakes.Select(mistake =>
			{
				DeviceTargetV2 target = MixedLab.Target(lab, mistake.Node) with { ServiceKey = mistake.WrongKey };
				return (target, new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(5) });
			})],
			cancellationToken);

		// Assert
		Assert.All(reachable, run => Assert.True(run.Probe.Connected, $"{run.Target.Name}: {run.Probe.ErrorCode}: {run.Probe.Error}"));
		Assert.All(reachable, run => Assert.Equal(labFixture.HostKey(run.Target.Name)["SHA256:".Length..], run.Probe.HostKeyFingerprintSha256));
		foreach (ProbeRun run in refused)
		{
			Assert.False(run.Probe.Connected);
			Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, run.Probe.ErrorCode);
			Assert.Equal(DeviceFailureKind.HostKeyRejected, run.Probe.FailureKind);
			Assert.False(run.Probe.IsRetriable);
			Assert.Equal(1, run.History.Scheduled(PROBE_ACTIVITY));
			Assert.Equal(0, run.History.Count(ClabHistory.TIMER_CREATED));
		}
	}

	/// <summary>
	/// A credential domain with request-level connection overrides OFF (<see cref="MixedLab.LockedDomain"/>: the FRR node and credentials) serves exactly its own device. A request that names the domain's own host, port
	/// and type connects (the control); a request that names another device type, another port, or a host that is not even on this network is refused as <c>Unsupported</c>. The unroutable host proves the refusal comes
	/// BEFORE any login: a connection attempt to it would sit out the 15 s connection timeout and end as <c>ConnectFailed</c> or <c>Timeout</c>. Non-retriable, one probe, no timer, no long wait. The refusal is raised
	/// by the worker, not returned by a probe, so the wait reports it with the code and the retry flag and without a category.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_DomainWithOverridesOff_ServesOnlyItsOwnDeviceAndRefusesTheRestBeforeAnyLogin()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, extraDomains: [labFixture.LockedDomain(lab)], cancellationToken: cancellationToken);
		DeviceTargetV2 own = MixedLab.Target(lab, MixedLab.FRR) with { ServiceKey = MixedLab.LOCKED_KEY };
		DeviceTargetV2 otherType = own with { Name = "frr-as-srl", DeviceType = ClabLabs.SRL_DEVICE_TYPE };
		DeviceTargetV2 otherPort = MixedLab.Target(lab, MixedLab.H1) with { ServiceKey = MixedLab.LOCKED_KEY };
		DeviceTargetV2 unroutable = own with { Name = "test-net", Host = "203.0.113.1", Port = 22 };

		// Act
		IReadOnlyList<ProbeRun> runs = await WaitAllAsync(
			host,
			[.. ((DeviceTargetV2[])[own, otherType, otherPort, unroutable]).Select(static target => (target, new DeviceWaitInputV2(target) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(5) }))],
			cancellationToken);

		// Assert
		ProbeRun control = runs.Single(static run => run.Target.Name == MixedLab.FRR);
		Assert.True(control.Probe.Connected, $"{control.Probe.ErrorCode}: {control.Probe.Error}");
		Assert.Equal(ClabLabs.FRR_DEVICE_TYPE, control.Probe.DeviceType);
		foreach (ProbeRun run in runs.Where(static run => run.Target.Name != MixedLab.FRR))
		{
			string what = $"{run.Target.Name} ({run.Target.Host}:{run.Target.Port} as {run.Target.DeviceType})";
			Assert.False(run.Probe.Connected, what);
			Assert.True(run.Probe.ErrorCode == DeviceErrorCodes.UNSUPPORTED, $"{what} ended as {run.Probe.ErrorCode}: {run.Probe.Error}");
			Assert.Contains("AllowRequestConnectionOverride is false", run.Probe.Error, StringComparison.Ordinal);
			Assert.Null(run.Probe.FailureKind);
			Assert.False(run.Probe.IsRetriable);
			Assert.True(run.Probe.Duration < TimeSpan.FromSeconds(10), $"{what} waited {run.Probe.Duration.TotalSeconds:F1} s: the refusal must come before any connection attempt.");
			Assert.Equal(1, run.History.Scheduled(PROBE_ACTIVITY));
			Assert.Equal(0, run.History.Count(ClabHistory.TIMER_CREATED));
		}
	}

	#endregion

	#region One command, four vendors

	/// <summary>
	/// <c>Fleet/RunCommands</c> with a command every device of the lab accepts, <c>show version</c> (the Linux hosts through the <c>show</c> shim the fixture installs): one spec goes to four different drivers and each
	/// entry holds the OUTPUT AND PROMPT OF ITS OWN DEVICE. The output is checked against that vendor's own marker and against the markers of every other vendor (a request routed to the wrong device would show another
	/// vendor's text), and the prompt names the node (VyOS's <c>show version</c> prints no host name, so its prompt is the one discriminator all four drivers share).
	/// </summary>
	[Fact]
	public async Task FleetRunCommands_ShowVersionOnEveryVendor_EachEntryHoldsItsOwnDevicesOutputAndPrompt()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		List<DeviceTargetV2> targets = labFixture.MixedTargets(lab);
		FleetRunInputV2 input = new(targets, new CommandRunSpecV2([MixedLab.COMMON_COMMAND])) { IncludeOutputs = true, Retry = _singleAttempt };

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		(OrchestrationState state, FleetResultV2? result) = await host.RunAsync<FleetRunInputV2, FleetResultV2>(
			NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, input, cancellationToken);
		Note($"Fleet/RunCommands '{MixedLab.COMMON_COMMAND}' on {targets.Count} devices: {stopwatch.Elapsed.TotalSeconds:F1} s.");

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		FleetSummaryV2 summary = result!.Summary;
		Assert.Equal(targets.Count, summary.Total);
		Assert.Equal(targets.Count, summary.Succeeded);
		Assert.Equal(0, summary.Failed);
		Assert.False(summary.Aborted);
		Assert.Equal(targets.Select(static target => target.Name), summary.Devices.Select(static entry => entry.Name));

		Dictionary<string, Regex> markers = new(StringComparer.Ordinal)
		{
			[MixedLab.SRL] = new(@"Hostname\s*:\s*srl\b[\s\S]*OS\s*:\s*SR Linux", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
			[MixedLab.FRR] = new(@"FRRouting \d+\.\d+[\s\S]*\(frr\)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
			[MixedLab.VYOS] = new(@"Version:\s+VyOS \d{4}\.\d+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)),
			[MixedLab.H1] = new(@"^mixed-lab-linux-host h1 version\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1)),
			[MixedLab.H2] = new(@"^mixed-lab-linux-host h2 version\r?$", RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromSeconds(1)),
		};
		foreach (FleetDeviceEntryV2 entry in summary.Devices)
		{
			Assert.Equal(nameof(DeviceOutcome.Succeeded), entry.Outcome);
			Assert.Null(entry.ErrorCode);
			DeviceCommandResultV2 command = Assert.Single(Assert.IsType<DeviceCommandBatchResultV2>(entry.Commands).Results);
			Assert.Equal(MixedLab.COMMON_COMMAND, command.Command);
			Assert.Null(command.ErrorCode);
			string output = command.Output ?? string.Empty;
			Assert.Matches(markers[entry.Name], output);
			foreach ((string other, Regex marker) in markers.Where(pair => pair.Key != entry.Name && !(MixedLab.Node(pair.Key).IsHost && MixedLab.Node(entry.Name).IsHost)))
			{
				Assert.False(marker.IsMatch(output), $"The output of {entry.Name} matches the marker of {other}: {output}");
			}

			Assert.Contains(entry.Name, command.Prompt, StringComparison.Ordinal);
		}
	}

	#endregion

	private static void Note(string message)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(message);
		TestContext.Current.SendDiagnosticMessage(message);
	}

	private static string Describe(ConfigPushResultV2 result) =>
		$"{result.Outcome} code={result.ErrorCode} error={result.Error} applied={result.ChangeApplied} partial={result.PartiallyApplied} committed={result.Committed} saved={result.Saved} rollback={result.RollbackAttempted}";

	/// <summary>Starts a <c>Device/WaitUntilReachable</c> run for each input at the same time (they are different devices), waits for all, and returns each run with its probe and its history.</summary>
	private static async Task<IReadOnlyList<ProbeRun>> WaitAllAsync(NetTillerWorkerHost host, IReadOnlyList<(DeviceTargetV2 Target, DeviceWaitInputV2 Input)> inputs, CancellationToken cancellationToken)
	{
		List<(DeviceTargetV2 Target, OrchestrationInstance Instance)> started = [];
		foreach ((DeviceTargetV2 target, DeviceWaitInputV2 input) in inputs)
		{
			started.Add((target, await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input)));
		}

		List<ProbeRun> runs = [];
		foreach ((DeviceTargetV2 target, OrchestrationInstance instance) in started)
		{
			(OrchestrationState state, DeviceProbeResultV2? probe) = await host.WaitAsync<DeviceProbeResultV2>(instance, cancellationToken: cancellationToken);
			Assert.True(state.OrchestrationStatus == OrchestrationStatus.Completed, $"{target.Name}: the wait ended as {state.OrchestrationStatus}: {state.Output}");
			Assert.NotNull(probe);
			ClabHistory history = (await host.GetHistoryAsync(instance.InstanceId))!;
			runs.Add(new ProbeRun(target, probe!, history));
		}

		return runs;
	}

	/// <summary>One finished <c>Device/WaitUntilReachable</c> run: the target it was asked about, the probe it returned and its history.</summary>
	private sealed record ProbeRun(DeviceTargetV2 Target, DeviceProbeResultV2 Probe, ClabHistory History);
}
