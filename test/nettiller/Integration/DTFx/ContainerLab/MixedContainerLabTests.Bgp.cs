// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <content>BGP convergence and rollback between the routers of the lab, configured by NetTiller with a polling verification.</content>
public sealed partial class MixedContainerLabTests
{
	private const string SRL_BGP_GROUP = "nt-m3-peers";

	private const string SRL_BGP_ROOT = "/ network-instance default protocols bgp";

	private static readonly TimeSpan _bgpPollInterval = TimeSpan.FromSeconds(3);

	#region BGP convergence and rollback

	/// <summary>
	/// SR Linux (AS 65002) and FRR (AS 65003) are configured for eBGP over <c>LINK2</c> by two <c>Config/Push</c> runs that start together (different devices): each applies its side and then POLLS (durable timers, every
	/// 3 s, up to 90 s) the state of the session from its own device, so a side finishes only when the session is really up. Both end <c>Applied</c> with the neighbour <c>established</c> as each device itself reports it
	/// (SR Linux <c>session-state</c>, FRR <c>BGP state = Established</c>) and with the other router's id and AS. Two further runs then take ALL the BGP configuration out again, and both routers' complete configuration
	/// is byte-identical to what it was before the test.
	/// </summary>
	[Fact]
	public async Task Bgp_SrlAndFrrPushedTogether_ConvergeAndAllBgpConfigurationIsRemovedAfterwards()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await MixedAddressing.EnableFrrDaemonAsync(lab, MixedLab.FRR, "bgpd", cancellationToken);
		string srlBefore = await MixedLinks.SnapshotAsync(lab, MixedLab.SRL, cancellationToken);
		string frrBefore = await MixedLinks.SnapshotAsync(lab, MixedLab.FRR, cancellationToken);
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		MixedNode srl = MixedLab.Node(MixedLab.SRL);
		MixedNode frr = MixedLab.Node(MixedLab.FRR);
		MixedPort srlPort = MixedLinks.End(labFixture, "LINK2", MixedLab.SRL);
		MixedPort frrPort = MixedLinks.End(labFixture, "LINK2", MixedLab.FRR);
		TimeSpan window = TimeSpan.FromSeconds(90);

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			IReadOnlyList<BgpRun> configured = await PushConcurrentlyAsync(
				host,
				[
					new BgpPush(MixedLab.SRL, MixedLab.Target(lab, MixedLab.SRL), SrlBgp(frrPort.Address, frr.AutonomousSystem!.Value, window)),
					new BgpPush(MixedLab.FRR, MixedLab.Target(lab, MixedLab.FRR), FrrBgp(srlPort.Address, srl.AutonomousSystem!.Value, window)),
				],
				cancellationToken);
			TimeSpan convergence = stopwatch.Elapsed;
			string srlSession = await MixedAddressing.SrlRunAsync(lab, MixedLab.SRL, $"info from state {SRL_BGP_ROOT} neighbor {frrPort.Address}", cancellationToken);
			string frrSession = await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, $"show bgp neighbors {srlPort.Address}", cancellationToken);

			stopwatch.Restart();
			IReadOnlyList<BgpRun> removed = await PushConcurrentlyAsync(
				host,
				[
					new BgpPush(MixedLab.SRL, MixedLab.Target(lab, MixedLab.SRL), SrlBgpRemoval()),
					new BgpPush(MixedLab.FRR, MixedLab.Target(lab, MixedLab.FRR), FrrBgpRemoval(frr.AutonomousSystem.Value)),
				],
				cancellationToken);
			Note($"SR Linux <-> FRR: both sides applied and verified in {convergence.TotalSeconds:F1} s (verify attempts {string.Join(", ", configured.Select(static run => $"{run.Push.Name} {run.Result.VerifyAttempts}"))}); removal {stopwatch.Elapsed.TotalSeconds:F1} s.");

			// Assert
			foreach (BgpRun run in configured.Concat(removed))
			{
				Assert.True(run.Result.Outcome == ConfigPushOutcome.Applied, $"{run.Push.Name}: {Describe(run.Result)}");
				Assert.Null(run.Result.ErrorCode);
			}

			Assert.All(configured, static run => Assert.True(run.Result.VerifyAttempts >= 1, $"{run.Push.Name} did not verify."));
			Assert.True(configured.Single(static run => run.Push.Name == MixedLab.SRL).Result.Committed);
			Assert.Matches(@"\bsession-state\s+established\b", srlSession);
			Assert.Matches($@"\bpeer-as\s+{frr.AutonomousSystem}\b", srlSession);
			Assert.Matches($@"\bpeer-router-id\s+{Regex.Escape(frr.Loopback!)}\b", srlSession);
			Assert.Matches(@"BGP state = Established", frrSession);
			Assert.Contains($"remote AS {srl.AutonomousSystem}", frrSession, StringComparison.Ordinal);
			Assert.Contains($"remote router ID {srl.Loopback}", frrSession, StringComparison.Ordinal);
			await AssertBgpGoneAsync(lab, srlBefore, frrBefore, cancellationToken);
		}
		finally
		{
			await ForceBgpRemovalAsync(lab, frr.AutonomousSystem!.Value);
		}
	}

	/// <summary>
	/// A wrong peer AS: FRR is told that SR Linux is AS 65099 (it is 65002) while SR Linux is configured correctly, so the session can never reach <c>Established</c> (FRR rejects SR Linux's OPEN). Both sides run
	/// the same push-and-verify as the converging test, but with a 30 s window: neither verification passes, so BOTH runs end <c>RolledBack</c> with <c>VerifyFailed</c>, having polled more than once and having run
	/// their rollback (<c>no router bgp 65003</c> on FRR, a committed <c>delete</c> of the BGP tree on SR Linux). The neighbour is then absent from the running configuration of both routers, as the devices themselves show,
	/// and the full configuration of both is byte-identical to the one before the test.
	/// </summary>
	[Fact]
	public async Task Bgp_WrongPeerAs_NeverEstablishesSoBothSidesRollBackAndLeaveNoBgpBehind()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await MixedAddressing.EnableFrrDaemonAsync(lab, MixedLab.FRR, "bgpd", cancellationToken);
		string srlBefore = await MixedLinks.SnapshotAsync(lab, MixedLab.SRL, cancellationToken);
		string frrBefore = await MixedLinks.SnapshotAsync(lab, MixedLab.FRR, cancellationToken);
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		MixedNode frr = MixedLab.Node(MixedLab.FRR);
		MixedPort srlPort = MixedLinks.End(labFixture, "LINK2", MixedLab.SRL);
		MixedPort frrPort = MixedLinks.End(labFixture, "LINK2", MixedLab.FRR);
		const int wrongAs = 65099;
		TimeSpan window = TimeSpan.FromSeconds(30);

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			IReadOnlyList<BgpRun> runs = await PushConcurrentlyAsync(
				host,
				[
					new BgpPush(MixedLab.SRL, MixedLab.Target(lab, MixedLab.SRL), SrlBgp(frrPort.Address, frr.AutonomousSystem!.Value, window)),
					new BgpPush(MixedLab.FRR, MixedLab.Target(lab, MixedLab.FRR), FrrBgp(srlPort.Address, wrongAs, window)),
				],
				cancellationToken);
			Note($"Wrong peer AS {wrongAs}: both runs ended in {stopwatch.Elapsed.TotalSeconds:F1} s ({string.Join("; ", runs.Select(static run => $"{run.Push.Name} {run.Result.Outcome} after {run.Result.VerifyAttempts} verify attempts"))}).");

			// Assert
			foreach (BgpRun run in runs)
			{
				Assert.True(run.Result.Outcome == ConfigPushOutcome.RolledBack, $"{run.Push.Name}: {Describe(run.Result)}");
				Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, run.Result.ErrorCode);
				Assert.True(run.Result.RollbackAttempted, $"{run.Push.Name}: the rollback was not attempted.");
				Assert.True(run.Result.VerifyAttempts >= 2, $"{run.Push.Name}: only {run.Result.VerifyAttempts} verify attempt(s) in a 30 s window with a 3 s interval.");
				Assert.True(run.History.Count(ClabHistory.TIMER_CREATED) >= 1, $"{run.Push.Name}: the verification polled without a durable timer.");
			}

			Assert.True(runs.Single(static run => run.Push.Name == MixedLab.SRL).Result.Committed, "SR Linux's change was committed before the verification failed.");
			Assert.DoesNotContain("neighbor", await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", cancellationToken), StringComparison.Ordinal);
			Assert.DoesNotContain("router bgp", await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", cancellationToken), StringComparison.Ordinal);
			Assert.DoesNotContain(frrPort.Address, await MixedAddressing.SrlRunAsync(lab, MixedLab.SRL, "info from running / network-instance default protocols", cancellationToken), StringComparison.Ordinal);
			await AssertBgpGoneAsync(lab, srlBefore, frrBefore, cancellationToken);
		}
		finally
		{
			await ForceBgpRemovalAsync(lab, frr.AutonomousSystem!.Value);
		}
	}

	/// <summary>
	/// VyOS (needs the VyOS image). VyOS (AS 65004) and FRR (AS 65003) become eBGP neighbours over <c>LINK4</c>: a VyOS commit (<c>set protocols bgp ...</c>) and an FRR push start together, each polling its own
	/// device (<c>show ip bgp neighbors</c> on VyOS, <c>show bgp neighbors</c> on FRR) until <c>BGP state = Established</c>. Both end <c>Applied</c>; then both sides are removed again by NetTiller (on VyOS
	/// <c>delete protocols</c>, not <c>delete protocols bgp</c>: the latter leaves an empty <c>protocols</c> node behind, which would change the VyOS backup) and both configurations are identical to the ones before the test.
	/// </summary>
	[Fact]
	public async Task Bgp_VyosAndFrrPushedTogether_ConvergeAndAllBgpConfigurationIsRemovedAfterwards()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		labFixture.RequireVyos();
		await MixedAddressing.EnableFrrDaemonAsync(lab, MixedLab.FRR, "bgpd", cancellationToken);
		string vyosBefore = await MixedLinks.SnapshotAsync(lab, MixedLab.VYOS, cancellationToken);
		string frrBefore = await MixedLinks.SnapshotAsync(lab, MixedLab.FRR, cancellationToken);
		Assert.DoesNotContain("protocols", vyosBefore, StringComparison.Ordinal);
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		MixedNode vyos = MixedLab.Node(MixedLab.VYOS);
		MixedNode frr = MixedLab.Node(MixedLab.FRR);
		MixedPort vyosPort = MixedLinks.End(labFixture, "LINK4", MixedLab.VYOS);
		MixedPort frrPort = MixedLinks.End(labFixture, "LINK4", MixedLab.FRR);
		TimeSpan window = TimeSpan.FromSeconds(90);

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			IReadOnlyList<BgpRun> configured = await PushConcurrentlyAsync(
				host,
				[
					new BgpPush(MixedLab.VYOS, MixedLab.Target(lab, MixedLab.VYOS), VyosBgp(frrPort.Address, frr.AutonomousSystem!.Value, vyos.AutonomousSystem!.Value, window)),
					new BgpPush(MixedLab.FRR, MixedLab.Target(lab, MixedLab.FRR), FrrBgp(vyosPort.Address, vyos.AutonomousSystem.Value, window)),
				],
				cancellationToken);
			TimeSpan convergence = stopwatch.Elapsed;
			string vyosSession = await MixedAddressing.VyosOpAsync(lab, MixedLab.VYOS, $"show ip bgp neighbors {frrPort.Address}", cancellationToken);
			string frrSession = await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, $"show bgp neighbors {vyosPort.Address}", cancellationToken);

			stopwatch.Restart();
			IReadOnlyList<BgpRun> removed = await PushConcurrentlyAsync(
				host,
				[
					new BgpPush(MixedLab.VYOS, MixedLab.Target(lab, MixedLab.VYOS), VyosBgpRemoval()),
					new BgpPush(MixedLab.FRR, MixedLab.Target(lab, MixedLab.FRR), FrrBgpRemoval(frr.AutonomousSystem.Value)),
				],
				cancellationToken);
			Note($"VyOS <-> FRR: both sides applied and verified in {convergence.TotalSeconds:F1} s (verify attempts {string.Join(", ", configured.Select(static run => $"{run.Push.Name} {run.Result.VerifyAttempts}"))}); removal {stopwatch.Elapsed.TotalSeconds:F1} s.");

			// Assert
			foreach (BgpRun run in configured.Concat(removed))
			{
				Assert.True(run.Result.Outcome == ConfigPushOutcome.Applied, $"{run.Push.Name}: {Describe(run.Result)}");
				Assert.Null(run.Result.ErrorCode);
			}

			Assert.All(configured, static run => Assert.True(run.Result.VerifyAttempts >= 1, $"{run.Push.Name} did not verify."));
			Assert.Contains("BGP state = Established", vyosSession, StringComparison.Ordinal);
			Assert.Contains($"remote AS {frr.AutonomousSystem}, local AS {vyos.AutonomousSystem}", vyosSession, StringComparison.Ordinal);
			Assert.Contains("BGP state = Established", frrSession, StringComparison.Ordinal);
			Assert.Contains($"remote AS {vyos.AutonomousSystem}", frrSession, StringComparison.Ordinal);
			AssertSameConfiguration(vyosBefore, await MixedLinks.SnapshotAsync(lab, MixedLab.VYOS, cancellationToken), MixedLab.VYOS);
			AssertSameConfiguration(frrBefore, await MixedLinks.SnapshotAsync(lab, MixedLab.FRR, cancellationToken), MixedLab.FRR);
		}
		finally
		{
			await ForceBgpRemovalAsync(lab, frr.AutonomousSystem!.Value);
			await ForceVyosBgpRemovalAsync(lab);
		}
	}

	#endregion

	/// <summary>One push of a BGP test: which router, the target and the change.</summary>
	private sealed record BgpPush(string Name, DeviceTargetV2 Target, ConfigChangeV2 Change);

	/// <summary>One finished BGP push with its result and the history of its orchestration.</summary>
	private sealed record BgpRun(BgpPush Push, ConfigPushResultV2 Result, ClabHistory History);

	/// <summary>The verification of a BGP change: the commands, the pattern that says the session is up, a 3 s interval without back-off, and the window.</summary>
	private static ConfigVerifyV2 BgpVerify(string command, string pattern, TimeSpan window) =>
		new([command], [pattern]) { Timeout = window, Interval = _bgpPollInterval, BackoffCoefficient = 1.0, MaxInterval = _bgpPollInterval };

	/// <summary>SR Linux's side of an eBGP session: the minimal accepted tree (AS, router id, IPv4 unicast, one group with the peer AS, one neighbour in it), committed; verified by <c>session-state</c> from the state datastore.</summary>
	private static ConfigChangeV2 SrlBgp(string neighbor, int peerAs, TimeSpan window)
	{
		MixedNode srl = MixedLab.Node(MixedLab.SRL);
		return new ConfigChangeV2(
		[
			$"set {SRL_BGP_ROOT} admin-state enable",
			$"set {SRL_BGP_ROOT} autonomous-system {srl.AutonomousSystem}",
			$"set {SRL_BGP_ROOT} router-id {srl.Loopback}",
			$"set {SRL_BGP_ROOT} afi-safi ipv4-unicast admin-state enable",
			$"set {SRL_BGP_ROOT} group {SRL_BGP_GROUP} peer-as {peerAs}",
			$"set {SRL_BGP_ROOT} neighbor {neighbor} peer-group {SRL_BGP_GROUP}",
		])
		{
			CommitAfter = true,
			Verify = BgpVerify($"info from state {SRL_BGP_ROOT} neighbor {neighbor} session-state", @"session-state\s+established\b", window),
			RollbackCommands = [$"delete {SRL_BGP_ROOT}"],
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
		};
	}

	/// <summary>FRR's side of an eBGP session: <c>bgpd</c> must be running; no export policy requirement, a 5 s connect timer (FRR drives the convergence: the other vendors' default connect retry is 120 s) and short BGP timers.</summary>
	private static ConfigChangeV2 FrrBgp(string neighbor, int peerAs, TimeSpan window)
	{
		MixedNode frr = MixedLab.Node(MixedLab.FRR);
		return new ConfigChangeV2(
		[
			$"router bgp {frr.AutonomousSystem}",
			$"bgp router-id {frr.Loopback}",
			"no bgp ebgp-requires-policy",
			"timers bgp 3 9",
			$"neighbor {neighbor} remote-as {peerAs}",
			$"neighbor {neighbor} timers connect 5",
		])
		{
			Verify = BgpVerify($"show bgp neighbors {neighbor}", @"BGP state = Established", window),
			RollbackCommands = [$"no router bgp {frr.AutonomousSystem}"],
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
		};
	}

	/// <summary>VyOS's side of an eBGP session (system AS, one neighbour with IPv4 unicast), committed; verified by <c>show ip bgp neighbors</c>. The rollback is <c>delete protocols</c> (see the VyOS test).</summary>
	private static ConfigChangeV2 VyosBgp(string neighbor, int peerAs, int localAs, TimeSpan window) => new(
	[
		$"set protocols bgp system-as {localAs}",
		$"set protocols bgp neighbor {neighbor} remote-as {peerAs}",
		$"set protocols bgp neighbor {neighbor} address-family ipv4-unicast",
	])
	{
		CommitAfter = true,
		Verify = BgpVerify($"show ip bgp neighbors {neighbor}", @"BGP state = Established", window),
		RollbackCommands = ["delete protocols"],
		BackupBeforeChange = false,
		CaptureAfterChange = false,
		SaveMode = ConfigPushSaveMode.None,
	};

	private static ConfigChangeV2 SrlBgpRemoval() => new([$"delete {SRL_BGP_ROOT}"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

	private static ConfigChangeV2 FrrBgpRemoval(int autonomousSystem) => new([$"no router bgp {autonomousSystem}"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

	private static ConfigChangeV2 VyosBgpRemoval() => new(["delete protocols"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

	/// <summary>Starts one <c>Config/Push</c> per BGP push at the same time (they are different devices), waits for all and returns each run with the history of its orchestration.</summary>
	private static async Task<IReadOnlyList<BgpRun>> PushConcurrentlyAsync(NetTillerWorkerHost host, IReadOnlyList<BgpPush> pushes, CancellationToken cancellationToken)
	{
		List<(BgpPush Push, OrchestrationInstance Instance)> started = [];
		foreach (BgpPush push in pushes)
		{
			started.Add((push, await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(push.Target, push.Change))));
		}

		List<BgpRun> runs = [];
		foreach ((BgpPush push, OrchestrationInstance instance) in started)
		{
			(OrchestrationState state, ConfigPushResultV2? result) = await host.WaitAsync<ConfigPushResultV2>(instance, cancellationToken: cancellationToken);
			Assert.True(state.OrchestrationStatus == OrchestrationStatus.Completed, $"{push.Name}: the push ended as {state.OrchestrationStatus}: {state.Output}");
			Assert.NotNull(result);
			runs.Add(new BgpRun(push, result!, (await host.GetHistoryAsync(instance.InstanceId))!));
		}

		return runs;
	}

	/// <summary>Asserts that no BGP configuration is left on SR Linux or FRR (each device's own view) and that both configurations are byte-identical to the snapshots taken before the test.</summary>
	private static async Task AssertBgpGoneAsync(DeployedContainerLab lab, string srlBefore, string frrBefore, CancellationToken cancellationToken)
	{
		string frr = await MixedLinks.SnapshotAsync(lab, MixedLab.FRR, cancellationToken);
		string srl = await MixedLinks.SnapshotAsync(lab, MixedLab.SRL, cancellationToken);
		Assert.DoesNotContain("bgp", frr, StringComparison.Ordinal);
		Assert.DoesNotContain("bgp", await MixedAddressing.SrlRunAsync(lab, MixedLab.SRL, "info from running / network-instance default", cancellationToken), StringComparison.Ordinal);
		AssertSameConfiguration(frrBefore, frr, MixedLab.FRR);
		AssertSameConfiguration(srlBefore, srl, MixedLab.SRL);
	}

	/// <summary>Takes the BGP configuration off FRR and SR Linux with the vendors' own tools when a test left any (the restore path of a test that failed halfway); a failure is noted, not thrown.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	private static async Task ForceBgpRemovalAsync(DeployedContainerLab lab, int frrAutonomousSystem)
	{
		try
		{
			if ((await MixedAddressing.FrrRunAsync(lab, MixedLab.FRR, "show running-config", CancellationToken.None)).Contains("router bgp", StringComparison.Ordinal))
			{
				Note("Removing the BGP configuration of FRR with vtysh (a test left it).");
				_ = await MixedAddressing.FrrConfigAsync(lab, MixedLab.FRR, [$"no router bgp {frrAutonomousSystem}"], CancellationToken.None);
			}

			if ((await MixedAddressing.SrlRunAsync(lab, MixedLab.SRL, "info from running / network-instance default", CancellationToken.None)).Contains("bgp", StringComparison.Ordinal))
			{
				Note("Removing the BGP configuration of SR Linux with sr_cli (a test left it).");
				_ = await MixedAddressing.SrlScriptAsync(lab, MixedLab.SRL, ["enter candidate private", $"delete {SRL_BGP_ROOT}", "commit now"], CancellationToken.None);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			Note($"Removing the BGP configuration after a failed test did not work: {ex.GetType().Name}: {ex.Message}");
		}
	}

	/// <summary>Takes the BGP configuration off VyOS (<c>delete protocols</c>) through the Core client when a test left any; a failure is noted, not thrown.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	private async Task ForceVyosBgpRemovalAsync(DeployedContainerLab lab)
	{
		try
		{
			if ((await MixedAddressing.VyosOpAsync(lab, MixedLab.VYOS, "show configuration commands", CancellationToken.None)).Contains("set protocols", StringComparison.Ordinal))
			{
				Note("Removing the BGP configuration of VyOS (a test left it).");
				using MixedVyosClient vyos = MixedVyosClient.Create(lab, labFixture);
				await vyos.CommitAsync(["delete protocols"], CancellationToken.None);
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			Note($"Removing the VyOS BGP configuration after a failed test did not work: {ex.GetType().Name}: {ex.Message}");
		}
	}
}
