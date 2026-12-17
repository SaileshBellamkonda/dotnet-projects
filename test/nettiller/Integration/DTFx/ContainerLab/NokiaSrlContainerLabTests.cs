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
public sealed partial class NokiaSrlContainerLabTests(NokiaSrlLab labFixture) : IClassFixture<NokiaSrlLab>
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
