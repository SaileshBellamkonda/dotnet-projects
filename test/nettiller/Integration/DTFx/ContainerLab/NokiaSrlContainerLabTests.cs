// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The real <c>NetTiller.DTFx</c> orchestrations and <c>NetTiller.DTFx.Activities</c> activities, running the new <c>nokia_srl</c> driver and the <c>nokia_srl</c> PortDown profile against a REAL Nokia SR Linux node
/// (<c>ghcr.io/nokia/srlinux:26.7.2</c>) deployed by containerlab. These are the first tests that check the driver and the classifier against text a real device produced rather than text captured into a fixture.
/// </summary>
/// <remarks>
/// <para>
/// The lab is <see cref="NokiaSrlLab"/>: the router with nine linked ports and an Alpine peer, shared by the whole class. Each test owns its port, so no test sees another's link state. A port is given a real "port
/// down" condition by bringing the peer's end down; the router answers <c>lower-layer-down</c>, which is the operational-down case the PortDown remediation targets. An administratively disabled port is made with a
/// committed <c>set / interface ethernet-1/N admin-state disable</c> and reads <c>port-admin-disabled</c>.
/// </para>
/// <para>
/// There is no sleep anywhere. A test waits for the router's own report (<see cref="SrlCli"/>, <c>sr_cli</c> through <c>containerlab exec</c>, which does not go through the driver under test) or for an event in the
/// orchestration's history. A NetTiller session on SR Linux costs about three seconds, so the orchestrations here are slow compared with the Linux ones, and their timeouts are set for that.
/// </para>
/// <para>
/// The private candidate of <c>admin</c> belongs to the account and outlives the SSH session: that is what the discard tests check the driver against.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "SrLinux")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NokiaSrlContainerLabTests(NokiaSrlLab labFixture) : IClassFixture<NokiaSrlLab>
{
	private const string SYSTEM_INFORMATION_COMMAND = "info from running / system information";

	private const string SEND_CONFIG = "NetTiller/Config/Send";

	private const string DETECT_NAME = "NetTiller/Test/DetectOnly";

	private const string DETECT_VERSION = "V2";

	private static readonly TimeSpan _verifyTimeout = TimeSpan.FromSeconds(45);

	private static readonly TimeSpan _verifyInterval = TimeSpan.FromSeconds(3);

	private static DeviceTargetV2 Target(DeployedContainerLab lab) =>
		ClabLabs.Target(lab, NokiaSrlLab.SRL_NODE, ClabLabs.SRL_DEVICE_TYPE, ClabLabs.SRL_SSH_PORT);

	private static Task<NetTillerWorkerHost> StartHostAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =>
		NetTillerWorkerHost.StartAsync(ClabLabs.SrlDeviceOptions(lab, NokiaSrlLab.SRL_NODE), cancellationToken);

	private static string Interface(int port) => ClabLabs.SrlInterface(port);

	private static string PeerInterface(int port) => $"eth{port}";

	private static string Describe(ConfigPushResultV2 result) =>
		$"{result.Outcome} code={result.ErrorCode} error={result.Error} applied={result.ChangeApplied} partial={result.PartiallyApplied} committed={result.Committed} saved={result.Saved} rollback={result.RollbackAttempted}";

	private static ConfigVerifyV2 SystemInformationVerify(string expectPattern) => new([SYSTEM_INFORMATION_COMMAND], [expectPattern])
	{
		Timeout = _verifyTimeout,
		Interval = _verifyInterval,
		BackoffCoefficient = 1.0,
		MaxInterval = _verifyInterval,
	};

	private static ConfigVerifyV2 SystemInformationAbsent(string forbidPattern) => new([SYSTEM_INFORMATION_COMMAND], [])
	{
		ForbidPatterns = [forbidPattern],
		Timeout = _verifyTimeout,
		Interval = _verifyInterval,
		BackoffCoefficient = 1.0,
		MaxInterval = _verifyInterval,
	};

	private static PortDownInputV2 PortDownInput(DeviceTargetV2 target, IReadOnlyList<string> interfaces, PortDownActions actions) => new(target, interfaces)
	{
		Actions = actions,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.FromSeconds(2),
		MaxBounceAttempts = 1,
		RecoveryInterval = TimeSpan.FromSeconds(3),
		RecoveryTimeout = TimeSpan.FromSeconds(45),
		StabilizationPeriod = TimeSpan.Zero,
	};

	private static async Task<(PortDownResultV2 Result, OrchestrationState State)> RunPortDownAsync(NetTillerWorkerHost host, PortDownInputV2 input, CancellationToken cancellationToken)
	{
		(OrchestrationState state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.Outcome} {result.ErrorCode}: {result.Error}");
		Assert.Equal(ClabLabs.SRL_DEVICE_TYPE, result.DeviceType);
		return (result, state);
	}

	private static async Task<ConfigPushResultV2> PushAsync(NetTillerWorkerHost host, DeviceTargetV2 target, ConfigChangeV2 change, CancellationToken cancellationToken)
	{
		(OrchestrationState state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, change), cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		return result!;
	}

	private static async Task<(DeviceRunResultV2 Result, ClabHistory History)> RunCommandsAsync(NetTillerWorkerHost host, DeviceTargetV2 target, CommandRunSpecV2 spec, CancellationToken cancellationToken, bool expectSuccess = true)
	{
		(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, new DeviceRunInputV2(target, spec), cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		if (expectSuccess)
		{
			Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.Outcome} {result.ErrorCode}: {result.Error}");
		}

		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		return (result!, history);
	}

	/// <summary>Disables a port administratively with a committed <c>set</c>, through NetTiller, and returns once the router itself reports the port <c>port-admin-disabled</c>.</summary>
	private static async Task DisablePortAsync(NetTillerWorkerHost host, DeployedContainerLab lab, int port, CancellationToken cancellationToken)
	{
		string name = Interface(port);
		ConfigChangeV2 disable = new([$"set / interface {name} admin-state disable"])
		{
			CommitAfter = true,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
			Verify = new ConfigVerifyV2([$"show interface {name}"], ["port-admin-disabled"]) { Timeout = _verifyTimeout, Interval = _verifyInterval },
		};

		ConfigPushResultV2 pushed = await PushAsync(host, Target(lab), disable, cancellationToken);
		Assert.True(pushed.Outcome == ConfigPushOutcome.Applied, Describe(pushed));
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "disable", cancellationToken: cancellationToken);
	}

	#region Connection, commands, detection

	/// <summary>Verifies the connection probe (the activity behind <c>Device/WaitUntilReachable</c>) against the real router: it connects, names the driver, reports the device's own prompt, SSH server version and host key.</summary>
	[Fact]
	public async Task WaitUntilReachable_OnARealSrLinux_ConnectsAndReportsTheDevicesOwnIdentity()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceWaitInputV2 input = new(Target(lab)) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(3) };

		// Act
		(OrchestrationState state, DeviceProbeResultV2? probe) = await host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input, cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(probe);
		Assert.True(probe!.Connected, $"{probe.ErrorCode}: {probe.Error}");
		Assert.Null(probe.ErrorCode);
		Assert.Equal(ClabLabs.SRL_DEVICE_TYPE, probe.DeviceType);
		Assert.Equal($"A:admin@{NokiaSrlLab.SRL_NODE}#", probe.Prompt);
		Assert.StartsWith("SSH-2.0-OpenSSH", probe.ServerVersion, StringComparison.Ordinal);
		Assert.False(string.IsNullOrEmpty(probe.HostKeyName));
		Assert.Matches("^[A-Za-z0-9+/]{43}$", probe.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies <c>Device/RunCommands</c> against the real router: the version block comes back without the device's prompt or its context line, a one-line state read returns exactly its line, and a command the CLI
	/// rejects is flagged only because the request names an error pattern (a failed command is not an error of the batch).
	/// </summary>
	[Fact]
	public async Task RunCommands_OnARealSrLinux_ReturnsCleanOutputAndFlagsTheRejectedCommand()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		CommandRunSpecV2 spec = new(["show /version", $"info from state interface {Interface(NokiaSrlLab.ALREADY_UP_PORT)} oper-state", "frobnicate"])
		{
			ErrorPattern = "^Parsing error:",
			StopOnError = false,
		};

		// Act
		(DeviceRunResultV2 result, _) = await RunCommandsAsync(host, Target(lab), spec, cancellationToken, expectSuccess: false);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.ErrorCode);
		IReadOnlyList<DeviceCommandResultV2> commands = result.Commands!.Results;
		Assert.Equal(3, commands.Count);
		Assert.Matches($@"Hostname\s*:\s*{NokiaSrlLab.SRL_NODE}\b", commands[0].Output);
		Assert.Matches(@"Software Version\s*:\s*v\d+\.\d+\.\d+", commands[0].Output);
		Assert.Equal("oper-state up", commands[1].Output?.Trim());
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, commands[2].ErrorCode);
		Assert.Null(commands[0].ErrorCode);
		Assert.Null(commands[1].ErrorCode);
		Assert.All(commands, command =>
		{
			Assert.Equal($"A:admin@{NokiaSrlLab.SRL_NODE}#", command.Prompt);
			Assert.DoesNotContain("--{", command.Output ?? string.Empty, StringComparison.Ordinal);
			Assert.DoesNotContain("A:admin@", command.Output ?? string.Empty, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Pins what <c>Device/Detect</c> really answers for a real SR Linux: the <c>nokia_srl</c> signatures (the <c>Welcome to the Nokia SR Linux CLI.</c> line of the login, and the version block of
	/// <c>show version</c>) find it at accuracy 90 and nothing else scores, never <c>alcatel_sros</c> and never a false <c>linux</c>. Detection prepares the session before it probes (the CLI redraws its
	/// prompt and answers slowly), so the answer does not depend on when a reply is read.
	/// </summary>
	[Fact]
	public async Task DetectDeviceType_OnARealSrLinux_FindsNokiaSrlAndNothingElse()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		NetTillerOptions core = ClabLabs.SrlDeviceOptions(lab, NokiaSrlLab.SRL_NODE);
		core.DeviceType = null;
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([NetTillerDomain.Default(core)], [typeof(DetectOnlyOrchestration)], linuxRunningConfigCommand: null, cancellationToken);
		ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(NokiaSrlLab.SRL_NODE, ClabLabs.SRL_SSH_PORT);

		// Act
		(OrchestrationState state, DeviceDetectResultV2? detect) = await host.RunAsync<DetectInput, DeviceDetectResultV2>(DETECT_NAME, DETECT_VERSION, new DetectInput(endpoint.Host, endpoint.Port), cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(detect);
		Assert.True(detect!.Connected, $"{detect.ErrorCode}: {detect.Error}");
		Assert.Equal(ClabLabs.SRL_DEVICE_TYPE, detect.BestMatch);
		Assert.Equal(90, detect.BestAccuracy);
		Assert.Equal([ClabLabs.SRL_DEVICE_TYPE], (detect.Candidates ?? []).Select(static candidate => candidate.DeviceType));
	}

	#endregion

	#region Configuration push

	/// <summary>
	/// Verifies a committed push against the real router end to end: the line is staged and committed, the verification (a separate session) finds it in the running configuration, the router itself shows it, the
	/// configuration hash changed, a repeat of the same push is skipped by its guard without opening a configuration session, and the removal is committed too. Nothing is saved.
	/// </summary>
	[Fact]
	public async Task Push_WithCommit_CommitsTheChangeASecondSessionSeesAndRemovesItAgain()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-commit";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 set = new([$"set / system information location \"{marker}\""])
		{
			CommitAfter = true,
			Guard = new DeviceConfigGuardV2(SYSTEM_INFORMATION_COMMAND, SkipIfMatches: $@"location\s+{marker}\b"),
			Verify = SystemInformationVerify($@"location\s+{marker}\b"),
			SaveMode = ConfigPushSaveMode.None,
		};
		ConfigChangeV2 remove = new(["delete / system information location"])
		{
			CommitAfter = true,
			Verify = SystemInformationAbsent(@"location\s+\S"),
			SaveMode = ConfigPushSaveMode.None,
		};
		Assert.DoesNotContain(marker, await SrlCli.SystemInformationAsync(lab, cancellationToken), StringComparison.Ordinal);

		// Act
		(OrchestrationState appliedState, ConfigPushResultV2? applied) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, set), cancellationToken);
		string seenByTheRouter = await SrlCli.SystemInformationAsync(lab, cancellationToken);
		(DeviceRunResultV2 secondSession, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2([SYSTEM_INFORMATION_COMMAND]), cancellationToken);
		ConfigPushResultV2 again = await PushAsync(host, target, set, cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, remove, cancellationToken);
		string afterRemoval = await SrlCli.SystemInformationAsync(lab, cancellationToken);

		// Assert
		Assert.NotNull(applied);
		Assert.True(applied!.Outcome == ConfigPushOutcome.Applied, Describe(applied));
		Assert.True(applied.Committed);
		Assert.True(applied.ChangeApplied);
		Assert.False(applied.Saved);
		Assert.False(string.IsNullOrEmpty(applied.BeforeSha256));
		Assert.False(string.IsNullOrEmpty(applied.AfterSha256));
		Assert.NotEqual(applied.BeforeSha256, applied.AfterSha256);
		ClabHistory history = (await host.GetHistoryAsync(appliedState.OrchestrationInstance.InstanceId))!;
		Assert.Equal(1, history.Scheduled(SEND_CONFIG));
		Assert.Matches($@"location\s+{marker}\b", seenByTheRouter);
		Assert.Matches($@"location\s+{marker}\b", secondSession.Commands!.Results[0].Output);
		Assert.True(again.Outcome == ConfigPushOutcome.AlreadyApplied, Describe(again));
		Assert.False(again.Committed);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.True(removed.Committed);
		Assert.DoesNotContain(marker, afterRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the rejection path against the real router: a batch whose second <c>set</c> is a parse error ends <c>Failed</c> with the configuration-rejected code and no commit, the first, valid line is not left
	/// in the running configuration, and no staged line survives for the next session. For a platform whose private candidate is discarded when the session leaves configuration
	/// mode the worker reports that the device holds none of the lines it accepted (a retained count of zero), so the result is not <c>PartiallyApplied</c> and no rollback lines are sent (they would only reach a new,
	/// empty candidate, without a commit, and could undo nothing): <c>RollbackAttempted</c> is false. The router holds nothing (asserted below), which is what makes both flags true statements.
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedSet_FailsWithoutACommitAndLeavesNothingBehind()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-rejected";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		ConfigChangeV2 change = new([$"set / system information location \"{marker}\"", "set / bogus-path foo"])
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			RollbackCommands = ["delete / system information location"],
		};

		// Act
		ConfigPushResultV2 result = await PushAsync(host, Target(lab), change, cancellationToken);
		string running = await SrlCli.SystemInformationAsync(lab, cancellationToken);
		string candidates = await SrlCli.CandidatesAsync(lab, cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.Committed);
		Assert.False(result.ChangeApplied);
		Assert.False(result.PartiallyApplied, Describe(result));
		Assert.False(result.RollbackAttempted, Describe(result));
		Assert.DoesNotContain(marker, running, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the other rejection path against the real router: every line parses but the device refuses the COMMIT (<c>Error: Commit failed</c>, a reference to a subinterface that does not exist). The push ends
	/// <c>Failed</c> with the configuration-rejected code, nothing is committed, and the driver discarded the candidate the device kept. As in the rejected-set test the worker reports that the device holds none of the
	/// lines it staged (a retained count of zero, on a private-candidate platform), so the result is not partially applied, which matches what the router holds (asserted below).
	/// </summary>
	[Fact]
	public async Task Push_WithACommitTheDeviceRefuses_FailsAndDiscardsTheCandidate()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		ConfigChangeV2 change = new(["set / network-instance default interface ethernet-1/1.0"])
		{
			CommitAfter = true,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
		};

		// Act
		ConfigPushResultV2 result = await PushAsync(host, Target(lab), change, cancellationToken);
		string candidates = await SrlCli.CandidatesAsync(lab, cancellationToken);
		string running = await SrlCli.RunAsync(lab, "info from running / network-instance default", cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.Committed);
		Assert.False(result.ChangeApplied);
		Assert.False(result.PartiallyApplied, Describe(result));
		Assert.False(result.RollbackAttempted, Describe(result));
		Assert.DoesNotContain("ethernet-1/1.0", running, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies what the driver promises about uncommitted lines against the real device, which keeps a private candidate across SSH sessions: lines staged in a session that ends without a commit are DISCARDED by the
	/// driver when the session closes, so the next session finds an empty candidate and nothing reaches the running configuration. The same session sees its staged line (the control that proves the check can fail).
	/// </summary>
	[Fact]
	public async Task RunCommands_WithAnUncommittedStagedChange_DiscardsItWhenTheSessionEnds()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-staged";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);

		// Act
		(DeviceRunResultV2 staging, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2(["enter candidate private", $"set / system information contact {marker}", "diff"]), cancellationToken);
		string diffAfterwards = await SrlCli.CandidateDiffAsync(lab, cancellationToken);
		(DeviceRunResultV2 next, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2(["enter candidate private", "diff"]), cancellationToken);
		string running = await SrlCli.SystemInformationAsync(lab, cancellationToken);

		// Assert
		Assert.Contains(marker, staging.Commands!.Results[2].Output, StringComparison.Ordinal);
		Assert.True(string.IsNullOrWhiteSpace(diffAfterwards), $"The candidate still holds staged lines after the session that staged them ended:\n{diffAfterwards}");
		Assert.DoesNotContain("is not empty", next.Commands!.Results[0].Output, StringComparison.Ordinal);
		Assert.DoesNotContain(marker, next.Commands.Results[1].Output, StringComparison.Ordinal);
		Assert.DoesNotContain(marker, running, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the other half of the promise against the real device: lines another operator left staged in the private candidate of the account (it outlives their session) are not NetTiller's. The driver stages in
	/// a candidate of its own, so the commit of a new push commits only the push's own line, and the other operator's lines stay where they were, uncommitted.
	/// </summary>
	[Fact]
	public async Task Push_WithStaleLinesLeftInTheSharedCandidate_LeavesThemAndCommitsOnlyItsOwnLine()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string stale = "nt-it-stale";
		const string own = "nt-it-entry";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 change = new([$"set / system information location \"{own}\""])
		{
			CommitAfter = true,
			Verify = SystemInformationVerify($@"location\s+{own}\b"),
			SaveMode = ConfigPushSaveMode.None,
		};
		_ = await SrlCli.StageAsync(lab, [$"set / system information contact {stale}"], cancellationToken);
		string control = await SrlCli.CandidateDiffAsync(lab, cancellationToken);

		// Act
		ConfigPushResultV2 result = await PushAsync(host, target, change, cancellationToken);
		string running = await SrlCli.SystemInformationAsync(lab, cancellationToken);
		string staged = await SrlCli.CandidateDiffAsync(lab, cancellationToken);
		string candidates = await SrlCli.CandidatesAsync(lab, cancellationToken);
		_ = await SrlCli.DiscardAsync(lab, cancellationToken);

		// Remove the push's own line again.
		ConfigPushResultV2 removed = await PushAsync(host, target, new ConfigChangeV2(["delete / system information location"]) { CommitAfter = true, SaveMode = ConfigPushSaveMode.None }, cancellationToken);

		// Assert
		Assert.Contains(stale, control, StringComparison.Ordinal);
		Assert.True(result.Outcome == ConfigPushOutcome.Applied, Describe(result));
		Assert.Matches($@"location\s+{own}\b", running);
		Assert.DoesNotContain(stale, running, StringComparison.Ordinal);
		Assert.Contains(stale, staged, StringComparison.Ordinal);
		Assert.DoesNotContain("nettiller-", candidates, StringComparison.Ordinal);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
	}

	/// <summary>
	/// Verifies <c>SaveMode.Save</c> against the real router: the push reports itself saved (the driver requires the device's own <c>Saved current running configuration</c> reply to <c>save startup</c>), and the
	/// startup configuration file on the router really contains the change. The removal is committed and saved too.
	/// </summary>
	[Fact]
	public async Task Push_WithSaveModeSave_WritesTheChangeToTheStartupConfiguration()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-save";
		const string startupFile = "/etc/opt/srlinux/config.json";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 set = new([$"set / system information location \"{marker}\""])
		{
			CommitAfter = true,
			Verify = SystemInformationVerify($@"location\s+{marker}\b"),
			SaveMode = ConfigPushSaveMode.Save,
		};
		ConfigChangeV2 remove = new(["delete / system information location"])
		{
			CommitAfter = true,
			Verify = SystemInformationAbsent(@"location\s+\S"),
			SaveMode = ConfigPushSaveMode.Save,
		};

		// Act
		ConfigPushResultV2 saved = await PushAsync(host, target, set, cancellationToken);
		ContainerLabExecResult inStartup = await lab.ExecAsync(NokiaSrlLab.SRL_NODE, $"sh -c \"grep -o {marker} {startupFile} || echo absent\"", cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, remove, cancellationToken);
		ContainerLabExecResult afterRemoval = await lab.ExecAsync(NokiaSrlLab.SRL_NODE, $"sh -c \"grep -o {marker} {startupFile} || echo absent\"", cancellationToken);

		// Assert
		Assert.True(saved.Outcome == ConfigPushOutcome.Applied, Describe(saved));
		Assert.True(saved.Saved);
		Assert.Equal(marker, inStartup.Stdout.Trim());
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.True(removed.Saved);
		Assert.Equal("absent", afterRemoval.Stdout.Trim());
	}

	#endregion

	#region Configuration backup

	/// <summary>
	/// Verifies the configuration hash against the real router: two reads of the running configuration (<c>info from running /</c>, about two thousand lines) give the same hash, so a backup that passes the first hash
	/// back reports the device unchanged (no volatile line in the text); after a committed change the same previous hash reports it changed. Config/Backup and Fleet/Backup are both checked.
	/// </summary>
	[Fact]
	public async Task Backup_OfTheRunningConfiguration_IsStableUntilTheRouterIsChanged()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string marker = "nt-it-backup";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceTargetV2 target = Target(lab);

		async Task<ConfigBackupResultV2> BackupAsync(string? previous)
		{
			(OrchestrationState state, ConfigBackupResultV2? backup) = await host.RunAsync<ConfigBackupInputV2, ConfigBackupResultV2>(
				NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME, NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(target) { PreviousSha256 = previous }, cancellationToken);
			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			Assert.True(backup!.Outcome == DeviceOutcome.Succeeded, $"{backup.ErrorCode}: {backup.Error}");
			return backup;
		}

		async Task<FleetDeviceEntryV2> FleetBackupAsync(string previous)
		{
			FleetBackupInputV2 input = new([target]) { PreviousHashes = { [target.Name] = previous } };
			(OrchestrationState state, FleetResultV2? fleet) = await host.RunAsync<FleetBackupInputV2, FleetResultV2>(
				NetTillerDTFxConstants.ORCH_FLEET_BACKUP_NAME, NetTillerDTFxConstants.ORCH_FLEET_BACKUP_VERSION, input, cancellationToken);
			Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
			return Assert.Single(fleet!.Summary.Devices);
		}

		// Act
		ConfigBackupResultV2 first = await BackupAsync(previous: null);
		ConfigBackupResultV2 second = await BackupAsync(first.Sha256);
		FleetDeviceEntryV2 fleetUnchanged = await FleetBackupAsync(first.Sha256!);
		ConfigPushResultV2 pushed = await PushAsync(host, target, new ConfigChangeV2([$"set / system information location \"{marker}\""]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None }, cancellationToken);
		ConfigBackupResultV2 third = await BackupAsync(first.Sha256);
		FleetDeviceEntryV2 fleetChanged = await FleetBackupAsync(first.Sha256!);
		ConfigPushResultV2 removed = await PushAsync(host, target, new ConfigChangeV2(["delete / system information location"]) { CommitAfter = true, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None }, cancellationToken);
		ConfigBackupResultV2 restored = await BackupAsync(first.Sha256);

		// Assert
		Assert.False(string.IsNullOrEmpty(first.Sha256));
		Assert.Equal(first.Sha256, second.Sha256);
		Assert.False(second.Changed);
		Assert.False(fleetUnchanged.Failed);
		Assert.False(fleetUnchanged.Changed);
		Assert.True(pushed.Outcome == ConfigPushOutcome.Applied, Describe(pushed));
		Assert.NotEqual(first.Sha256, third.Sha256);
		Assert.True(third.Changed);
		Assert.True(fleetChanged.Changed);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.Equal(first.Sha256, restored.Sha256);
		Assert.False(restored.Changed);
	}

	#endregion

	#region Port down

	/// <summary>Verifies diagnose-only against a port whose peer is really down: the router says <c>lower-layer-down</c>, the classifier calls it operationally down, the four real diagnostics all run, and the router is left untouched.</summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_ClassifiesAPeerDownPortAndRunsTheRealDiagnostics()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.DIAGNOSE_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(port)], PortDownActions.Diagnose), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port1 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, port1.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, port1.Outcome);
		Assert.Equal(Interface(port), port1.DeviceInterface);
		IReadOnlyList<DeviceCommandResultV2> diagnostics = port1.Diagnostics!;
		Assert.Equal(4, diagnostics.Count);
		Assert.All(diagnostics, static diagnostic => Assert.True(diagnostic.IsSuccess(), $"{diagnostic.Command}: {diagnostic.ErrorCode} {diagnostic.Error}"));
		Assert.Contains("lower-layer-down", diagnostics[0].Output, StringComparison.Ordinal);
		Assert.Matches(@"Down reason\s*:\s*lower-layer-down", diagnostics[1].Output);
		Assert.Contains("oper-state down", diagnostics[2].Output, StringComparison.Ordinal);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a port that is up, and the management interface, against the real router: <c>ethernet-1/2</c> and <c>mgmt0</c> (the SSH path) are both up, so the orchestration reports <c>AlreadyUp</c> for both,
	/// with remediation requested, and pushes nothing. The management-interface deny list is never consulted, because policy is evaluated only for a port that is operationally down.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAPortThatIsUpAndTheManagementInterface_ReportsAlreadyUpAndChangesNothing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(NokiaSrlLab.ALREADY_UP_PORT), "mgmt0"], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		Assert.Equal(2, result.Interfaces.Count);
		Assert.All(result.Interfaces, static item =>
		{
			Assert.Equal(PortState.Up, item.InitialState);
			Assert.Equal(PortDownOutcome.AlreadyUp, item.Outcome);
			Assert.Equal(0, item.BounceAttempts);
		});
		Assert.Equal(Interface(NokiaSrlLab.ALREADY_UP_PORT), result.Interfaces[0].DeviceInterface);
		Assert.Equal("mgmt0", result.Interfaces[1].DeviceInterface);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
	}

	/// <summary>
	/// Verifies a port an operator disabled against the real router: the router reports <c>port-admin-disabled</c>, the classifier calls it administratively down, and with remediation requested the orchestration
	/// leaves it alone (<c>SkippedAdminDown</c>, no push), so the port is still disabled afterwards.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAnAdministrativelyDisabledPort_SkipsItAndLeavesItDisabled()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.ADMIN_DOWN_PORT;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		await DisablePortAsync(host, lab, port, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port3 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.AdminDown, port3.InitialState);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, port3.Outcome);
		Assert.Equal(0, port3.BounceAttempts);
		Assert.NotEmpty(port3.Diagnostics!);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "disable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a port the router does not have against the real device: <c>show interface ethernet-1/99</c> prints two rule lines and nothing between them (no error text), which the profile's NotFound pattern
	/// has to recognise; the same run's multi-interface status read classifies a down port, an up port and the missing one in one session.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAPortTheRouterDoesNotHave_ReportsNotFoundAlongsideTheOthers()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int downPort = NokiaSrlLab.MULTI_DOWN_PORT;
		const int upPort = NokiaSrlLab.MULTI_UP_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(downPort), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, downPort, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, _) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(downPort), Interface(upPort), "ethernet-1/99"], PortDownActions.Diagnose), cancellationToken);

		// Assert
		Assert.Equal(3, result.Interfaces.Count);
		Assert.Equal((PortState.OperDown, PortDownOutcome.Diagnosed), (result.Interfaces[0].InitialState, result.Interfaces[0].Outcome));
		Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[1].InitialState, result.Interfaces[1].Outcome));
		PortDownInterfaceResultV2 missing = result.Interfaces[2];
		Assert.Equal(PortState.NotFound, missing.InitialState);
		Assert.Equal(PortDownOutcome.NotFound, missing.Outcome);
		Assert.Null(missing.Diagnostics);
	}

	/// <summary>Verifies the dry run against a port whose peer is really down: the orchestration plans the real bounce (<c>set / interface ... admin-state disable</c> then <c>enable</c>) and changes nothing on the router.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceCommandsWithoutTouchingTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.PLANNED_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 planned = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, planned.InitialState);
		Assert.Equal(PortDownOutcome.Planned, planned.Outcome);
		Assert.Equal([$"set / interface {Interface(port)} admin-state disable", $"set / interface {Interface(port)} admin-state enable"], planned.PlannedCommands);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>Verifies the policy against a port whose peer is really down: a deny pattern naming the port stops the remediation (<c>SkippedByPolicy</c>), nothing is pushed, and the port stays administratively enabled.</summary>
	[Fact]
	public async Task PortDown_WithADenyPatternForAPeerDownPort_SkipsByPolicyWithoutPushing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.POLICY_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { DenyPatterns = [$"^{Regex.Escape(Interface(port))}$"] };

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, blocked.InitialState);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
		Assert.Equal(0, blocked.BounceAttempts);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a REAL recovery: the peer's end of the link is down, the orchestration shuts the port down administratively (a committed <c>set</c>) and, while it waits out the bounce delay, the peer comes back; the
	/// no-shutdown that follows brings the port up with carrier and the orchestration reports <c>Restored</c>. The peer is brought up by an event (the shutdown push finishing in the orchestration's history), not a sleep.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerComesBackDuringTheBounce_ReportsRestored()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.RESTORED_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { BounceDelay = TimeSpan.FromSeconds(6) };

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);
		_ = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME) >= 1,
			TimeSpan.FromSeconds(150),
			"the shutdown push to finish",
			cancellationToken);
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: true, cancellationToken);
		(OrchestrationState state, PortDownResultV2? result) = await host.WaitAsync<PortDownResultV2>(instance, cancellationToken: cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.ErrorCode}: {result.Error}");
		PortDownInterfaceResultV2 restored = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, restored.InitialState);
		Assert.True(restored.Outcome == PortDownOutcome.Restored, $"{restored.Outcome} {restored.ErrorCode}: {restored.Error}");
		Assert.Equal(1, restored.BounceAttempts);
		Assert.Equal(PortState.Up, restored.FinalState);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "up", TimeSpan.FromSeconds(10), cancellationToken);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>
	/// Verifies a bounce that cannot help against the real router: the peer stays down, so after the real shutdown and no-shutdown pushes the port is still operationally down and the orchestration reports
	/// <c>StillDown</c> after one attempt. The port is left administratively enabled, not shut down.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerStaysDown_RunsTheBounceAndReportsStillDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = NokiaSrlLab.STILL_DOWN_PORT;
		await ClabLabs.SetLinkAsync(lab, NokiaSrlLab.PEER_NODE, PeerInterface(port), up: false, cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Interface(port)], PortDownActions.DiagnoseAndRemediate) with { RecoveryTimeout = TimeSpan.FromSeconds(12) };

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 stillDown = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, stillDown.InitialState);
		Assert.True(stillDown.Outcome == PortDownOutcome.StillDown, $"{stillDown.Outcome} {stillDown.ErrorCode}: {stillDown.Error}");
		Assert.Equal(1, stillDown.BounceAttempts);
		Assert.Equal(PortState.OperDown, stillDown.FinalState);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Equal(2, history.ChildInstanceIds.Count);
		_ = await SrlCli.WaitForAdminStateAsync(lab, port, "enable", TimeSpan.FromSeconds(10), cancellationToken);
		_ = await SrlCli.WaitForOperStateAsync(lab, port, "down", TimeSpan.FromSeconds(10), cancellationToken);
	}

	#endregion

	private sealed record DetectInput(string Host, int Port) : BaseInput;

	/// <summary>A test-only orchestration that runs the <c>NetTiller/Device/Detect</c> activity alone and returns its raw result (the real orchestrations only use the best match).</summary>
	[Orchestration(Name = DETECT_NAME, Version = DETECT_VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class DetectOnlyOrchestration : OrchestrationBase<DetectInput, DeviceDetectResultV2>
	{
		protected override async Task<DeviceDetectResultV2> ExecuteAsync(EOrchestrationContext context, DetectInput input)
		{
			INetTillerCommandActivities activities = context.CreateClient<INetTillerCommandActivities>(null);
			return await activities.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(new DeviceConnectionOverrideV2(input.Host, input.Port, null))).ConfigureAwait(true);
		}
	}
}
