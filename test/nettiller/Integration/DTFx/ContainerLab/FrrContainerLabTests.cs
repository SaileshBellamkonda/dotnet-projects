// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The real <c>NetTiller.DTFx</c> orchestrations and <c>NetTiller.DTFx.Activities</c> activities, running the new <c>frr</c> driver and the <c>frr</c> PortDown profile against a REAL FRRouting node
/// (<c>quay.io/frrouting/frr:containerlab-10.7.1</c>, <c>vtysh</c> as the login shell) deployed by containerlab. Like the SR Linux tests, these check the driver and the classifier against text a real
/// device produced rather than text captured into a fixture.
/// </summary>
/// <remarks>
/// <para>
/// The lab is <see cref="FrrLab"/>: the router with eight linked ports and an Alpine peer, shared by the whole class. Each test owns its port, so no test sees another's link state. A port is given a real "port
/// down" condition by bringing the peer's end down: FRR answers <c>Interface ethN is up, line protocol is down</c> (administratively up, no carrier), which is the operational-down case the PortDown remediation
/// targets. An administratively shut down port is made with a configured <c>shutdown</c> and reads <c>Interface ethN is down</c>.
/// </para>
/// <para>
/// There is no sleep anywhere. A test waits for the router's own report (<see cref="FrrVtysh"/>, <c>vtysh -c</c> through <c>containerlab exec</c>, which does not go through the driver under test) or for an
/// event in the orchestration's history. FRR has no commit model: a pushed line takes effect at once, and a rejected line leaves the lines before it applied unless the change carries rollback commands.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "Frr")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrContainerLabTests(FrrLab labFixture) : IClassFixture<FrrLab>
{
	private const string SEND_CONFIG = "NetTiller/Config/Send";

	private const string DETECT_NAME = "NetTiller/Test/FrrDetectOnly";

	private const string DETECT_VERSION = "V2";

	private static readonly TimeSpan _verifyTimeout = TimeSpan.FromSeconds(15);

	private static readonly TimeSpan _verifyInterval = TimeSpan.FromSeconds(1);

	private static DeviceTargetV2 Target(DeployedContainerLab lab) =>
		ClabLabs.Target(lab, FrrLab.FRR_NODE, ClabLabs.FRR_DEVICE_TYPE, ClabLabs.FRR_SSH_PORT);

	private static NetTillerOptions Options(DeployedContainerLab lab, string password)
	{
		NetTillerOptions options = ClabLabs.FrrDeviceOptions(lab, FrrLab.FRR_NODE, password);
		options.ReadTimeout = TimeSpan.FromSeconds(30);
		return options;
	}

	private static Task<NetTillerWorkerHost> StartHostAsync(DeployedContainerLab lab, string password, CancellationToken cancellationToken) =>
		NetTillerWorkerHost.StartAsync(Options(lab, password), cancellationToken);

	private static string Port(int port) => $"eth{port}";

	private static string Describe(ConfigPushResultV2 result) =>
		$"{result.Outcome} code={result.ErrorCode} error={result.Error} applied={result.ChangeApplied} partial={result.PartiallyApplied} committed={result.Committed} saved={result.Saved} rollback={result.RollbackAttempted}";

	private static ConfigVerifyV2 RunningConfigVerify(string expectPattern) => new(["show running-config"], [expectPattern])
	{
		Timeout = _verifyTimeout,
		Interval = _verifyInterval,
		BackoffCoefficient = 1.0,
		MaxInterval = _verifyInterval,
	};

	private static ConfigVerifyV2 RunningConfigAbsent(string forbidPattern) => new(["show running-config"], [])
	{
		ForbidPatterns = [forbidPattern],
		Timeout = _verifyTimeout,
		Interval = _verifyInterval,
		BackoffCoefficient = 1.0,
		MaxInterval = _verifyInterval,
	};

	private static ConfigChangeV2 DescribePort(int port, string text, ConfigPushSaveMode save = ConfigPushSaveMode.None) => new([$"interface {Port(port)}", $"description {text}"])
	{
		Verify = RunningConfigVerify($@"^ description {Regex.Escape(text)}$"),
		SaveMode = save,
	};

	private static ConfigChangeV2 ClearDescription(int port, ConfigPushSaveMode save = ConfigPushSaveMode.None) => new([$"interface {Port(port)}", "no description"])
	{
		Verify = RunningConfigAbsent(@"^ description "),
		SaveMode = save,
	};

	private static PortDownInputV2 PortDownInput(DeviceTargetV2 target, IReadOnlyList<string> interfaces, PortDownActions actions) => new(target, interfaces)
	{
		Actions = actions,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.FromSeconds(1),
		MaxBounceAttempts = 1,
		RecoveryInterval = TimeSpan.FromSeconds(1),
		RecoveryTimeout = TimeSpan.FromSeconds(20),
		StabilizationPeriod = TimeSpan.Zero,
	};

	private static async Task<(PortDownResultV2 Result, OrchestrationState State)> RunPortDownAsync(NetTillerWorkerHost host, PortDownInputV2 input, CancellationToken cancellationToken)
	{
		(OrchestrationState state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input, cancellationToken);

		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(result);
		Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.Outcome} {result.ErrorCode}: {result.Error}");
		Assert.Equal(ClabLabs.FRR_DEVICE_TYPE, result.DeviceType);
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

	/// <summary>Brings the peer's end of a port down and waits until the router itself reports the port administratively up without carrier.</summary>
	private static async Task PeerDownAsync(DeployedContainerLab lab, int port, CancellationToken cancellationToken)
	{
		await ClabLabs.SetLinkAsync(lab, FrrLab.PEER_NODE, Port(port), up: false, cancellationToken);
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, Port(port), @"^Interface \S+ is up, line protocol is down$", cancellationToken: cancellationToken);
	}

	/// <summary>Shuts a port down administratively with a configured <c>shutdown</c>, through NetTiller, and returns once the router itself reports it down.</summary>
	private static async Task ShutDownPortAsync(NetTillerWorkerHost host, DeployedContainerLab lab, int port, CancellationToken cancellationToken)
	{
		ConfigChangeV2 shutdown = new([$"interface {Port(port)}", "shutdown"])
		{
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			SaveMode = ConfigPushSaveMode.None,
			Verify = new ConfigVerifyV2([$"show interface {Port(port)}"], ["Shutdown config is Enabled by CLI"]) { Timeout = _verifyTimeout, Interval = _verifyInterval },
		};

		ConfigPushResultV2 pushed = await PushAsync(host, Target(lab), shutdown, cancellationToken);
		Assert.True(pushed.Outcome == ConfigPushOutcome.Applied, Describe(pushed));
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, Port(port), $@"^Interface {Port(port)} is down$", cancellationToken: cancellationToken);
	}

	#region Connection, commands, detection

	/// <summary>Verifies the connection probe (the activity behind <c>Device/WaitUntilReachable</c>) against the real router: it connects through the login banner, names the driver, and reports the device's own prompt, SSH server version and host key.</summary>
	[Fact]
	public async Task WaitUntilReachable_OnARealFrr_ConnectsAndReportsTheDevicesOwnIdentity()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceWaitInputV2 input = new(Target(lab)) { Timeout = TimeSpan.FromSeconds(60), Interval = TimeSpan.FromSeconds(2) };

		// Act
		(OrchestrationState state, DeviceProbeResultV2? probe) = await host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input, cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(probe);
		Assert.True(probe!.Connected, $"{probe.ErrorCode}: {probe.Error}");
		Assert.Null(probe.ErrorCode);
		Assert.Equal(ClabLabs.FRR_DEVICE_TYPE, probe.DeviceType);
		Assert.Equal($"{FrrLab.FRR_NODE}#", probe.Prompt);
		Assert.StartsWith("SSH-2.0-OpenSSH", probe.ServerVersion, StringComparison.Ordinal);
		Assert.False(string.IsNullOrEmpty(probe.HostKeyName));
		Assert.Matches("^[A-Za-z0-9+/]{43}$", probe.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies <c>Device/RunCommands</c> against the real router: the interface report comes back as <c>vtysh</c> printed it, without the login banner, the command echo or the prompt; the texts of a missing interface
	/// and of an unknown command are exactly those the driver's error pattern was written from, and a request that names that pattern flags both.
	/// </summary>
	[Fact]
	public async Task RunCommands_OnARealFrr_ReturnsCleanOutputAndFlagsTheRealErrorTexts()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		CommandRunSpecV2 spec = new([$"show interface {Port(FrrLab.STEADY_PORT)}", $"show interface {FrrLab.MISSING_INTERFACE}", "frobnicate", "show running-config"])
		{
			ErrorPattern = @"^% (?:Unknown command|Can't find interface)",
			StopOnError = false,
		};

		// Act
		(DeviceRunResultV2 result, _) = await RunCommandsAsync(host, Target(lab), spec, cancellationToken, expectSuccess: false);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.ErrorCode);
		IReadOnlyList<DeviceCommandResultV2> commands = result.Commands!.Results;
		Assert.Equal(4, commands.Count);
		Assert.StartsWith($"Interface {Port(FrrLab.STEADY_PORT)} is up, line protocol is up", commands[0].Output, StringComparison.Ordinal);
		Assert.Contains("flags: <UP,LOWER_UP,BROADCAST,RUNNING,MULTICAST>", commands[0].Output, StringComparison.Ordinal);
		Assert.Null(commands[0].ErrorCode);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, commands[1].ErrorCode);
		Assert.Equal($"% Can't find interface {FrrLab.MISSING_INTERFACE}", commands[1].Output?.Trim());
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, commands[2].ErrorCode);
		Assert.Equal("% Unknown command: frobnicate", commands[2].Output?.Trim());
		Assert.Null(commands[3].ErrorCode);
		Assert.Contains($"hostname {FrrLab.FRR_NODE}", commands[3].Output, StringComparison.Ordinal);
		Assert.All(commands, command =>
		{
			Assert.Equal($"{FrrLab.FRR_NODE}#", command.Prompt);
			Assert.DoesNotContain("FRRouting -- containerlab image", command.Output ?? string.Empty, StringComparison.Ordinal);
			Assert.DoesNotContain($"{FrrLab.FRR_NODE}#", command.Output ?? string.Empty, StringComparison.Ordinal);
		});
	}

	/// <summary>
	/// Pins what <c>Device/Detect</c> really answers for a real FRR node: the <c>frr</c> signatures (the <c>Hello, this is FRRouting</c> greeting of <c>vtysh</c>, and <c>show version</c>) find it at
	/// accuracy 90 and nothing else scores, so a caller that leaves the device type unset on FRR gets the FRR driver.
	/// </summary>
	[Fact]
	public async Task DetectDeviceType_OnARealFrr_FindsFrrAndNothingElse()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		NetTillerOptions core = Options(lab, labFixture.Password);
		core.DeviceType = null;
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([NetTillerDomain.Default(core)], [typeof(DetectOnlyOrchestration)], linuxRunningConfigCommand: null, cancellationToken);
		ContainerLabNodeEndpoint endpoint = lab.GetNodeEndpoint(FrrLab.FRR_NODE, ClabLabs.FRR_SSH_PORT);

		// Act
		(OrchestrationState state, DeviceDetectResultV2? detect) = await host.RunAsync<DetectInput, DeviceDetectResultV2>(DETECT_NAME, DETECT_VERSION, new DetectInput(endpoint.Host, endpoint.Port), cancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		Assert.NotNull(detect);
		Assert.True(detect!.Connected, $"{detect.ErrorCode}: {detect.Error}");
		Assert.Equal(ClabLabs.FRR_DEVICE_TYPE, detect.BestMatch);
		Assert.Equal(90, detect.BestAccuracy);
		Assert.Equal([ClabLabs.FRR_DEVICE_TYPE], (detect.Candidates ?? []).Select(static candidate => candidate.DeviceType));
	}

	#endregion

	#region Configuration push

	/// <summary>
	/// Verifies a push against the real router end to end: an interface description is configured and verified in <c>show running-config</c>, the router itself shows it, the configuration hash changed, a repeat
	/// guarded by the description is skipped without opening a configuration session, the same lines pushed again WITHOUT the guard are accepted (the router answers the second <c>interface</c> line with a
	/// <c>% Configuration applied with notes</c> line that is not an error), and the removal is verified.
	/// </summary>
	[Fact]
	public async Task Push_OfAnInterfaceDescription_AppliesVerifiesAcceptsTheNotesLineAndRemovesIt()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-description";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 guarded = DescribePort(port, text) with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: $@"^ description {text}$") };
		Assert.DoesNotContain(text, await FrrVtysh.RunningConfigAsync(lab, cancellationToken), StringComparison.Ordinal);

		// Act
		(OrchestrationState appliedState, ConfigPushResultV2? applied) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, guarded), cancellationToken);
		string seenByTheRouter = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);
		ConfigPushResultV2 skipped = await PushAsync(host, target, guarded, cancellationToken);
		ConfigPushResultV2 again = await PushAsync(host, target, DescribePort(port, text), cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port), cancellationToken);
		string afterRemoval = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);

		// Assert
		Assert.NotNull(applied);
		Assert.True(applied!.Outcome == ConfigPushOutcome.Applied, Describe(applied));
		Assert.True(applied.ChangeApplied);
		Assert.False(applied.Committed);
		Assert.False(applied.Saved);
		Assert.False(string.IsNullOrEmpty(applied.BeforeSha256));
		Assert.False(string.IsNullOrEmpty(applied.AfterSha256));
		Assert.NotEqual(applied.BeforeSha256, applied.AfterSha256);
		ClabHistory history = (await host.GetHistoryAsync(appliedState.OrchestrationInstance.InstanceId))!;
		Assert.Equal(1, history.Scheduled(SEND_CONFIG));
		Assert.Matches($@"(?m)^interface {Port(port)}\r?\n description {text}\r?\n", seenByTheRouter);
		Assert.True(skipped.Outcome == ConfigPushOutcome.AlreadyApplied, Describe(skipped));
		Assert.True(again.Outcome == ConfigPushOutcome.Applied, Describe(again));
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.DoesNotContain(text, afterRemoval, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the rollback path against the real router: the first line of the change is valid and applied at once (FRR has no candidate), the second is rejected as <c>% Unknown command</c>; the push ends
	/// <c>RolledBack</c> with the configuration-rejected code, the rollback commands removed the valid line, and the session was left in privileged mode (the next command reports the plain prompt).
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedLine_RollsTheAppliedLineBackAndLeavesConfigurationMode()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-rollback";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 change = new([$"interface {Port(port)}", $"description {text}", "bogus-thing"])
		{
			SaveMode = ConfigPushSaveMode.None,
			RollbackCommands = [$"interface {Port(port)}", "no description"],
		};

		// Act
		ConfigPushResultV2 result = await PushAsync(host, target, change, cancellationToken);
		string running = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);
		(DeviceRunResultV2 next, _) = await RunCommandsAsync(host, target, new CommandRunSpecV2(["show interface eth2"]), cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.RolledBack, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.DoesNotContain(text, running, StringComparison.Ordinal);
		Assert.Equal($"{FrrLab.FRR_NODE}#", next.Commands!.Results[0].Prompt);
	}

	/// <summary>
	/// Verifies what a rejected line leaves behind when the change has no rollback commands: the push ends <c>Failed</c> with the configuration-rejected code and says it is PARTIALLY applied, and the router
	/// really does hold the valid first line (the description), which a following push then removes.
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedLineAndNoRollback_ReportsAPartialApplyThatIsReallyOnTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-partial";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 change = new([$"interface {Port(port)}", $"description {text}", "bogus-thing"]) { SaveMode = ConfigPushSaveMode.None };

		// Act
		ConfigPushResultV2 result = await PushAsync(host, target, change, cancellationToken);
		string running = await FrrVtysh.RunningConfigAsync(lab, cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port), cancellationToken);

		// Assert
		Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.True(result.PartiallyApplied);
		Assert.False(result.RollbackAttempted);
		Assert.Contains($"description {text}", running, StringComparison.Ordinal);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
	}

	/// <summary>
	/// Verifies <c>SaveMode.Save</c> against the real router: the push reports itself saved (<c>write memory</c> answered), and the configuration files <c>write memory</c> writes (one per daemon, under
	/// <c>/etc/frr</c>) really contain the change. The removal is saved too.
	/// </summary>
	[Fact]
	public async Task Push_WithSaveModeSave_WritesTheChangeToTheSavedConfigurationFiles()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		const string text = "nt-it-save";
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		DeviceTargetV2 target = Target(lab);

		// Act
		ConfigPushResultV2 saved = await PushAsync(host, target, DescribePort(port, text, ConfigPushSaveMode.Save), cancellationToken);
		string inFiles = await FrrVtysh.SavedConfigurationAsync(lab, text, cancellationToken);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port, ConfigPushSaveMode.Save), cancellationToken);
		string afterRemoval = await FrrVtysh.SavedConfigurationAsync(lab, text, cancellationToken);

		// Assert
		Assert.True(saved.Outcome == ConfigPushOutcome.Applied, Describe(saved));
		Assert.True(saved.Saved);
		Assert.Matches($@"^/etc/frr/\w+\.conf: description {text}$", inFiles);
		Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
		Assert.True(removed.Saved);
		Assert.Equal("absent", afterRemoval);
	}

	#endregion

	#region Configuration backup

	/// <summary>
	/// Verifies the configuration hash against the real router: two reads of <c>show running-config</c> give the same hash (the text holds no volatile line), so a backup that passes the first hash back reports the
	/// router unchanged; after a configured change the same previous hash reports it changed, and after the removal the hash is the first one again. Config/Backup and Fleet/Backup are both checked.
	/// </summary>
	[Fact]
	public async Task Backup_OfTheRunningConfiguration_IsStableUntilTheRouterIsChanged()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STEADY_PORT;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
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
		ConfigPushResultV2 pushed = await PushAsync(host, target, DescribePort(port, "nt-it-backup"), cancellationToken);
		ConfigBackupResultV2 third = await BackupAsync(first.Sha256);
		FleetDeviceEntryV2 fleetChanged = await FleetBackupAsync(first.Sha256!);
		ConfigPushResultV2 removed = await PushAsync(host, target, ClearDescription(port), cancellationToken);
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

	/// <summary>Verifies diagnose-only against a port whose peer is really down: FRR says <c>line protocol is down</c> with the <c>UP</c> flag, the classifier calls it operationally down, the diagnostic runs, and the router is left untouched.</summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_ClassifiesAPeerDownPortAndRunsTheRealDiagnostic()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.DIAGNOSE_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Port(port)], PortDownActions.Diagnose), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port1 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, port1.InitialState);
		Assert.Equal(PortDownOutcome.Diagnosed, port1.Outcome);
		Assert.Equal(Port(port), port1.DeviceInterface);
		DeviceCommandResultV2 diagnostic = Assert.Single(port1.Diagnostics!);
		Assert.True(diagnostic.IsSuccess(), $"{diagnostic.ErrorCode} {diagnostic.Error}");
		Assert.Contains("line protocol is down", diagnostic.Output, StringComparison.Ordinal);
		Assert.Contains("flags: <UP,BROADCAST,MULTICAST>", diagnostic.Output, StringComparison.Ordinal);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		Assert.Contains("Shutdown config is Not specified by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies a port that is up, a port the router does not have and the management interface against the real router in one status read: <c>eth2</c> and <c>eth0</c> (the SSH path) are up, so the orchestration
	/// reports <c>AlreadyUp</c> for both with remediation requested and pushes nothing (the management-interface deny list is never consulted, because policy is evaluated only for a port that is operationally down);
	/// <c>eth9</c> answers <c>% Can't find interface eth9</c> and is <c>NotFound</c>.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAnUpPortTheManagementInterfaceAndAMissingPort_ClassifiesEachAndChangesNothing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(
			host, PortDownInput(Target(lab), [Port(FrrLab.STEADY_PORT), "eth0", FrrLab.MISSING_INTERFACE], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		Assert.Equal(3, result.Interfaces.Count);
		Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[0].InitialState, result.Interfaces[0].Outcome));
		Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[1].InitialState, result.Interfaces[1].Outcome));
		Assert.Equal("eth0", result.Interfaces[1].DeviceInterface);
		PortDownInterfaceResultV2 missing = result.Interfaces[2];
		Assert.Equal(PortState.NotFound, missing.InitialState);
		Assert.Equal(PortDownOutcome.NotFound, missing.Outcome);
		Assert.Null(missing.Diagnostics);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
	}

	/// <summary>
	/// Verifies a port an operator shut down against the real router: FRR reports <c>Interface ethN is down</c> with <c>Shutdown config is Enabled by CLI</c> (and never the word "administratively"), the
	/// classifier calls it administratively down, and with remediation requested the orchestration leaves it alone (<c>SkippedAdminDown</c>, no push), so the port is still shut down afterwards.
	/// </summary>
	[Fact]
	public async Task PortDown_WithAnAdministrativelyShutDownPort_SkipsItAndLeavesItShutDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.ADMIN_DOWN_PORT;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		await ShutDownPortAsync(host, lab, port, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 port3 = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.AdminDown, port3.InitialState);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, port3.Outcome);
		Assert.Equal(0, port3.BounceAttempts);
		Assert.Contains($"Interface {Port(port)} is down", Assert.Single(port3.Diagnostics!).Output, StringComparison.Ordinal);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, Port(port), $@"^Interface {Port(port)} is down$", TimeSpan.FromSeconds(5), cancellationToken);
	}

	/// <summary>Verifies the dry run against a port whose peer is really down: the orchestration plans the real bounce (<c>interface ethN</c> + <c>shutdown</c>, then <c>interface ethN</c> + <c>no shutdown</c>) and changes nothing on the router.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceCommandsWithoutTouchingTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.PLANNED_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { DryRun = true }, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 planned = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, planned.InitialState);
		Assert.Equal(PortDownOutcome.Planned, planned.Outcome);
		Assert.Equal([$"interface {Port(port)}", "shutdown", $"interface {Port(port)}", "no shutdown"], planned.PlannedCommands);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		Assert.Contains("Shutdown config is Not specified by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>Verifies the policy against a port whose peer is really down: a deny pattern naming the port stops the remediation (<c>SkippedByPolicy</c>), nothing is pushed, and the port is not shut down.</summary>
	[Fact]
	public async Task PortDown_WithADenyPatternForAPeerDownPort_SkipsByPolicyWithoutPushing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.POLICY_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { DenyPatterns = [$"^{Port(port)}$"] };

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, input, cancellationToken);

		// Assert
		PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, blocked.InitialState);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
		Assert.Equal(0, blocked.BounceAttempts);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
		Assert.Contains("Shutdown config is Not specified by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the profile's management-interface deny list on a REAL operationally down interface. <c>eth0</c> itself cannot be down (it carries the SSH session), so the test creates a veth pair named
	/// <c>eth0.7</c> / <c>nt-m7</c> inside the node and leaves the far end down: the router reports <c>eth0.7</c> as <c>line protocol is down</c> (OperDown), its name matches the profile's management pattern
	/// <c>^eth0(\.\d+)?$</c>, and the orchestration reports <c>SkippedByPolicy</c> and pushes nothing, with no deny pattern in the request.
	/// </summary>
	[Fact]
	public async Task PortDown_WithADownInterfaceNamedLikeTheManagementInterface_IsSkippedByTheProfilesDenyList()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string name = "eth0.7";
		ContainerLabExecResult created = await lab.ExecAsync(FrrLab.FRR_NODE, $"ip link add {name} type veth peer name nt-m7", cancellationToken);
		Assert.True(created.ExitCode == 0, $"ip link add: {created.Stdout}{created.Stderr}");
		ContainerLabExecResult up = await lab.ExecAsync(FrrLab.FRR_NODE, $"ip link set {name} up", cancellationToken);
		Assert.True(up.ExitCode == 0, $"ip link set: {up.Stdout}{up.Stderr}");
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, name, @"^Interface \S+ is up, line protocol is down$", cancellationToken: cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);

		// Act
		(PortDownResultV2 result, OrchestrationState state) = await RunPortDownAsync(host, PortDownInput(Target(lab), [name], PortDownActions.DiagnoseAndRemediate), cancellationToken);

		// Assert
		PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
		Assert.Equal(PortState.OperDown, blocked.InitialState);
		Assert.Equal(name, blocked.DeviceInterface);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
		ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
		Assert.Empty(history.ChildInstanceIds);
	}

	/// <summary>
	/// Verifies a REAL recovery: the peer's end of the link is down, the orchestration shuts the port down (a configured <c>shutdown</c>) and, while it waits out the bounce delay, the peer comes back; the
	/// <c>no shutdown</c> that follows brings the port up with carrier and the orchestration reports <c>Restored</c>. The peer is brought up by an event (the shutdown push finishing in the orchestration's history), not a sleep.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerComesBackDuringTheBounce_ReportsRestored()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.RESTORED_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { BounceDelay = TimeSpan.FromSeconds(5) };

		// Act
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);
		_ = await host.WaitForHistoryAsync(
			instance.InstanceId,
			static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME) >= 1,
			TimeSpan.FromSeconds(60),
			"the shutdown push to finish",
			cancellationToken);
		await ClabLabs.SetLinkAsync(lab, FrrLab.PEER_NODE, Port(port), up: true, cancellationToken);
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
		_ = await FrrVtysh.WaitForInterfaceAsync(lab, Port(port), $@"^Interface {Port(port)} is up, line protocol is up$", TimeSpan.FromSeconds(10), cancellationToken);
		Assert.Contains("Shutdown config is Disabled by CLI", await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies a bounce that cannot help against the real router: the peer stays down, so after the real shutdown and no-shutdown pushes the port is still operationally down and the orchestration reports
	/// <c>StillDown</c> after one attempt. The port is left administratively enabled (<c>no shutdown</c>), not shut down.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenThePeerStaysDown_RunsTheBounceAndReportsStillDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const int port = FrrLab.STILL_DOWN_PORT;
		await PeerDownAsync(lab, port, cancellationToken);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, labFixture.Password, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [Port(port)], PortDownActions.DiagnoseAndRemediate) with { RecoveryTimeout = TimeSpan.FromSeconds(5) };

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
		string after = await FrrVtysh.RunAsync(lab, $"show interface {Port(port)}", cancellationToken);
		Assert.Matches($@"(?m)^Interface {Port(port)} is up, line protocol is down$", after);
		Assert.Contains("Shutdown config is Disabled by CLI", after, StringComparison.Ordinal);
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
