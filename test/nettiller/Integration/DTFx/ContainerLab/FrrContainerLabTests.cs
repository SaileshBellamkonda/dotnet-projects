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
public sealed partial class FrrContainerLabTests(FrrLab labFixture) : IClassFixture<FrrLab>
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
