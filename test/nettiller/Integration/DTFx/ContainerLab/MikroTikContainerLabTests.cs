// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The real <c>NetTiller.DTFx</c> orchestrations and <c>NetTiller.DTFx.Activities</c> activities, running the <c>mikrotik_routeros</c> driver and its PortDown profile against a REAL MikroTik RouterOS 7 node (a Cloud Hosted
/// Router that a community container image runs in QEMU) deployed by containerlab. Nothing here is scripted: the text the driver reads is what RouterOS prints.
/// </summary>
/// <remarks>
/// <para>
/// The lab is <see cref="MikroTikLab"/>: one router, no peer and no link, because the guest has a single network card and a containerlab data link never reaches it. A port is therefore given its state by what the test
/// creates on the router itself, and every state is one RouterOS really produces: a bridge runs (<c>R</c>); a disabled bridge is administratively down (<c>X</c>); an EoIP tunnel whose peer does not answer is enabled and never runs (no
/// flag), which is the operationally-down case PortDown targets; and a VLAN on a disabled bridge does not run either, until the bridge is enabled, which is how a port comes back during a bounce. Each test owns its
/// interfaces (see the constants of the lab), never touches <c>ether1</c> (the SSH path) and puts the router back in a <see langword="finally"/> block.
/// </para>
/// <para>
/// RouterOS has no configuration mode and no commit, so a pushed line takes effect when it is entered; a rejected line leaves the lines before it applied unless the change carries rollback commands. The router also
/// throttles SSH logins: after a burst of about twenty it refuses most logins like a wrong password (<c>Permission denied</c>) and accepts about one in ten seconds. The worker host of these tests therefore retries a login
/// the router refuses (<see cref="NetTillerDomain.RetriesRefusedLogins"/>), and the tests keep their own logins low by doing every read and change of a test on one session of the oracle client (<see cref="MikroTikNode"/>).
/// Each test writes how many logins it made and how many were refused to its output.
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "MikroTik")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikContainerLabTests(MikroTikLab labFixture) : IClassFixture<MikroTikLab>
{
	private const string REJECTION_PATTERN = @"(?m)^bad command name";

	private static readonly TimeSpan _settles = TimeSpan.FromSeconds(30);

	private static DeviceTargetV2 Target(DeployedContainerLab lab) =>
		ClabLabs.Target(lab, MikroTikLab.NODE, ClabLabs.MIKROTIK_DEVICE_TYPE, ClabLabs.MIKROTIK_SSH_PORT);

	private static string ListingOf(string name) => MikroTikNode.INTERFACE_BY_NAME + name;

	private static PortDownInputV2 PortDownInput(DeviceTargetV2 target, IReadOnlyList<string> interfaces, PortDownActions actions) => new(target, interfaces)
	{
		Actions = actions,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.FromSeconds(1),
		MaxBounceAttempts = 1,
		RecoveryInterval = TimeSpan.FromSeconds(5),
		RecoveryTimeout = TimeSpan.FromSeconds(30),
		StabilizationPeriod = TimeSpan.Zero,
	};

	private static ConfigVerifyV2 ListingVerify(string name, bool expectPresent) => new([ListingOf(name)], expectPresent ? [$@"\bname={Regex.Escape(name)}\b"] : [])
	{
		ForbidPatterns = expectPresent ? null : [$@"\bname={Regex.Escape(name)}\b"],
		Timeout = TimeSpan.FromSeconds(60),
		Interval = TimeSpan.FromSeconds(3),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromSeconds(3),
	};

	private static string Describe(ConfigPushResultV2 result) =>
		$"{result.Outcome} code={result.ErrorCode} error={result.Error} applied={result.ChangeApplied} partial={result.PartiallyApplied} committed={result.Committed} saved={result.Saved} rollback={result.RollbackAttempted}";

	private static string[] LinesOf(string? text) => [.. (text ?? string.Empty).Split('\n').Select(static line => line.TrimEnd('\r'))];

	private static void AssertCompleted(OrchestrationState state) =>
		Assert.True(state.OrchestrationStatus == OrchestrationStatus.Completed, $"The orchestration ended as {state.OrchestrationStatus}: {state.Output}");

	private static void Note(string message)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(message);
		TestContext.Current.SendDiagnosticMessage(message);
	}

	private static void NoteLogins(string scenario, NetTillerWorkerHost? host, MikroTikNode node) =>
		Note($"{scenario}: orchestration worker {(host is null ? "(none)" : host.Logins.ToString())}; oracle client {node.Logins}.");

	private static async Task<(PortDownResultV2 Result, OrchestrationState State)> RunPortDownAsync(NetTillerWorkerHost host, PortDownInputV2 input, CancellationToken cancellationToken)
	{
		(OrchestrationState state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input, cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(result);
		Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.Outcome} {result.ErrorCode}: {result.Error}");
		Assert.Equal(ClabLabs.MIKROTIK_DEVICE_TYPE, result.DeviceType);
		return (result, state);
	}

	private static async Task<ConfigPushResultV2> PushAsync(NetTillerWorkerHost host, DeviceTargetV2 target, ConfigChangeV2 change, CancellationToken cancellationToken)
	{
		(OrchestrationState state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
			NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(target, change), cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(result);
		return result!;
	}

	private static async Task<ConfigBackupResultV2> BackupAsync(NetTillerWorkerHost host, DeviceTargetV2 target, string? previousSha256, bool includeText, CancellationToken cancellationToken)
	{
		(OrchestrationState state, ConfigBackupResultV2? backup) = await host.RunAsync<ConfigBackupInputV2, ConfigBackupResultV2>(
			NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME, NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(target) { PreviousSha256 = previousSha256, IncludeText = includeText }, cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(backup);
		Assert.True(backup!.Outcome == DeviceOutcome.Succeeded, $"{backup.ErrorCode}: {backup.Error}");
		return backup;
	}

	private Task<NetTillerWorkerHost> StartHostAsync(DeployedContainerLab lab, CancellationToken cancellationToken) =>
		NetTillerWorkerHost.StartAsync([MikroTikNode.Domain(lab, labFixture.Password)], cancellationToken: cancellationToken);

	#region Connection, commands

	/// <summary>Records the image that really ran: its id and digest, and the version the router itself reports.</summary>
	[Fact]
	public async Task Lab_RecordsTheImageThatRan()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);

		// Act
		CommandResult resource = await node.Client.SendCommandAsync(node.Target, "/system resource print", null, cancellationToken);

		// Assert
		Note($"RouterOS image: {labFixture.ImageDescription}");
		NoteLogins("Lab_RecordsTheImageThatRan", host: null, node);
		Assert.False(string.IsNullOrWhiteSpace(labFixture.ImageDescription));
		Assert.Matches(@"(?m)^\s*version:\s*" + Regex.Escape(ClabLabs.ExpectedMikroTikVersion(labFixture.Image)), resource.Output);
		Assert.Matches(@"(?m)^\s*platform:\s+MikroTik\s*$", resource.Output);
	}

	/// <summary>Verifies the connection probe (the activity behind <c>Device/WaitUntilReachable</c>) against the real router: it logs in with the password the preparation set, names the driver, and reports the prompt, SSH server version and host key.</summary>
	[Fact]
	public async Task WaitUntilReachable_OnARealRouterOs_ConnectsAndReportsTheDevicesOwnIdentity()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		DeviceWaitInputV2 input = new(Target(lab)) { Timeout = TimeSpan.FromSeconds(120), Interval = TimeSpan.FromSeconds(5) };

		// Act
		(OrchestrationState state, DeviceProbeResultV2? probe) = await host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input, cancellationToken);
		NoteLogins("WaitUntilReachable", host, node);

		// Assert
		AssertCompleted(state);
		Assert.NotNull(probe);
		Assert.True(probe!.Connected, $"{probe.ErrorCode}: {probe.Error}");
		Assert.Null(probe.ErrorCode);
		Assert.Equal(ClabLabs.MIKROTIK_DEVICE_TYPE, probe.DeviceType);
		Assert.Matches(@"^\[admin@\S+\] >$", probe.Prompt);
		Assert.StartsWith("SSH-2.0-ROSSSH", probe.ServerVersion, StringComparison.Ordinal);
		Assert.False(string.IsNullOrEmpty(probe.HostKeyName));
		Assert.Matches("^[A-Za-z0-9+/]{43}$", probe.HostKeyFingerprintSha256);
	}

	/// <summary>
	/// Verifies <c>Device/RunCommands</c> against the real router: the version, the identity and a listing come back as RouterOS printed them, without the command echo or the prompt; a command RouterOS does not know
	/// is answered with the text the driver's rejection pattern was written from, and a request that names that pattern flags exactly that command.
	/// </summary>
	[Fact]
	public async Task RunCommands_OnARealRouterOs_ReturnsCleanOutputAndFlagsTheRejectedCommand()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		CommandRunSpecV2 spec = new(["/system resource print", "/system identity print", "/bogus", ListingOf("ether1")])
		{
			ErrorPattern = REJECTION_PATTERN,
			StopOnError = false,
		};

		// Act
		(OrchestrationState state, DeviceRunResultV2? result) = await host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(
			NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, new DeviceRunInputV2(Target(lab), spec), cancellationToken);
		NoteLogins("RunCommands", host, node);

		// Assert
		AssertCompleted(state);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Failed, result!.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.ErrorCode);
		IReadOnlyList<DeviceCommandResultV2> commands = result.Commands!.Results;
		Assert.Equal(4, commands.Count);
		Assert.Matches(@"(?m)^\s*version:\s*" + Regex.Escape(ClabLabs.ExpectedMikroTikVersion(labFixture.Image)), commands[0].Output);
		Assert.Null(commands[0].ErrorCode);
		Assert.Matches(@"(?m)^\s*name:\s*\S+", commands[1].Output);
		Assert.Null(commands[1].ErrorCode);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, commands[2].ErrorCode);
		Assert.Equal("bad command name bogus (line 1 column 2)", commands[2].Output?.Trim());
		Assert.Null(commands[3].ErrorCode);
		Assert.Equal("ether1", RouterOsListing.NameOf(Assert.Single(RouterOsListing.Items(commands[3].Output ?? string.Empty))));
		Assert.All(commands, static command =>
		{
			Assert.Matches(@"^\[admin@\S+\] >$", command.Prompt);
			Assert.DoesNotContain("] >", command.Output ?? string.Empty, StringComparison.Ordinal);
		});
	}

	#endregion

	#region Configuration push and backup

	/// <summary>
	/// Verifies a push of one line against the real router end to end: a bridge is created and verified by the listing the router prints, the router itself reads it back running, the configuration hash changed, a repeat guarded by
	/// the listing is skipped without sending the line again, and the removal is verified by the bridge being gone.
	/// </summary>
	[Fact]
	public async Task Push_OfOneLine_AppliesVerifiesReadsBackSkipsTheGuardedRepeatAndRemovesIt()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.PUSH_BRIDGE;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		DeviceTargetV2 target = Target(lab);
		ConfigChangeV2 add = new([$"/interface bridge add name={bridge}"])
		{
			SaveMode = ConfigPushSaveMode.None,
			Guard = new DeviceConfigGuardV2(ListingOf(bridge), SkipIfMatches: $@"\bname={Regex.Escape(bridge)}\b"),
			Verify = ListingVerify(bridge, expectPresent: true),
		};
		ConfigChangeV2 remove = new([MikroTikNode.RemoveBridge(bridge)])
		{
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			Verify = ListingVerify(bridge, expectPresent: false),
		};

		try
		{
			// Act
			ConfigPushResultV2 applied = await PushAsync(host, target, add, cancellationToken);
			string? flags = await node.UseSessionAsync((session, token) => MikroTikNode.WaitForFlagsAsync(session, bridge, "R", _settles, token), cancellationToken);
			ConfigPushResultV2 skipped = await PushAsync(host, target, add, cancellationToken);
			ConfigPushResultV2 removed = await PushAsync(host, target, remove, cancellationToken);
			string? gone = await node.UseSessionAsync((session, token) => MikroTikNode.FlagsAsync(session, bridge, token), cancellationToken);

			// Assert
			Assert.True(applied.Outcome == ConfigPushOutcome.Applied, Describe(applied));
			Assert.True(applied.ChangeApplied);
			Assert.False(applied.Committed);
			Assert.False(applied.Saved);
			Assert.False(string.IsNullOrEmpty(applied.BeforeSha256));
			Assert.False(string.IsNullOrEmpty(applied.AfterSha256));
			Assert.NotEqual(applied.BeforeSha256, applied.AfterSha256);
			Assert.Equal("R", flags);
			Assert.True(skipped.Outcome == ConfigPushOutcome.AlreadyApplied, Describe(skipped));
			Assert.True(removed.Outcome == ConfigPushOutcome.Applied, Describe(removed));
			Assert.Null(gone);
		}
		finally
		{
			NoteLogins("Push", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
		}
	}

	/// <summary>
	/// Verifies the rollback path against the real router: the first line of the change is valid and applied at once (RouterOS has no candidate), the second is rejected as <c>bad command name</c>, and the third is never
	/// written. The push ends <c>RolledBack</c> with the configuration-rejected code, the rollback commands removed the first line's bridge, and the router has neither it nor the bridge of the third line.
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedLine_RollsTheAppliedLineBack()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		ConfigChangeV2 change = new([$"/interface bridge add name={MikroTikLab.REJECTED_BRIDGE}", "/nt-dx-bogus", $"/interface bridge add name={MikroTikLab.NEVER_BRIDGE}"])
		{
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			RollbackCommands = [MikroTikNode.RemoveBridge(MikroTikLab.REJECTED_BRIDGE)],
		};

		try
		{
			// Act
			ConfigPushResultV2 result = await PushAsync(host, Target(lab), change, cancellationToken);
			(string? rejected, string? never) = await node.UseSessionAsync(
				async (session, token) => (await MikroTikNode.FlagsAsync(session, MikroTikLab.REJECTED_BRIDGE, token), await MikroTikNode.FlagsAsync(session, MikroTikLab.NEVER_BRIDGE, token)),
				cancellationToken);

			// Assert
			Assert.True(result.Outcome == ConfigPushOutcome.RolledBack, Describe(result));
			Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
			Assert.True(result.RollbackAttempted);
			Assert.Null(rejected);
			Assert.Null(never);
		}
		finally
		{
			NoteLogins("Push (rejected, rolled back)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(MikroTikLab.REJECTED_BRIDGE), MikroTikNode.RemoveBridge(MikroTikLab.NEVER_BRIDGE));
		}
	}

	/// <summary>
	/// Verifies what a rejected line leaves behind when the change has no rollback commands: the push ends <c>Failed</c> with the configuration-rejected code and says it is PARTIALLY applied, and the router really does hold the
	/// bridge of the first line (running) and not the bridge of the line after the rejected one.
	/// </summary>
	[Fact]
	public async Task Push_WithARejectedLineAndNoRollback_ReportsAPartialApplyThatIsReallyOnTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		ConfigChangeV2 change = new([$"/interface bridge add name={MikroTikLab.REJECTED_BRIDGE}", "/nt-dx-bogus", $"/interface bridge add name={MikroTikLab.NEVER_BRIDGE}"])
		{
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
		};

		try
		{
			// Act
			ConfigPushResultV2 result = await PushAsync(host, Target(lab), change, cancellationToken);
			(string? rejected, string? never) = await node.UseSessionAsync(
				async (session, token) => (await MikroTikNode.FlagsAsync(session, MikroTikLab.REJECTED_BRIDGE, token), await MikroTikNode.FlagsAsync(session, MikroTikLab.NEVER_BRIDGE, token)),
				cancellationToken);

			// Assert
			Assert.True(result.Outcome == ConfigPushOutcome.Failed, Describe(result));
			Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
			Assert.True(result.PartiallyApplied, Describe(result));
			Assert.False(result.RollbackAttempted);
			Assert.Equal("R", rejected);
			Assert.Null(never);
		}
		finally
		{
			NoteLogins("Push (rejected, partial)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(MikroTikLab.REJECTED_BRIDGE), MikroTikNode.RemoveBridge(MikroTikLab.NEVER_BRIDGE));
		}
	}

	/// <summary>
	/// Verifies the export and its hash against the real router: <c>/export</c> starts with a date header that changes every second. The text of a backup is what the router printed, header included, and the hash is taken over
	/// the normalized text, which drops the header: two backups taken seconds apart print different headers and give the same hash, and the second reports the router unchanged; after a bridge is created the hash differs, and after it
	/// is removed the hash is the first one again. The text keeps the <c>system id</c> line. The system id differs per router, so no assertion names its value and nothing writes it to the output.
	/// </summary>
	[Fact]
	public async Task Backup_OfTheExport_IsStableUntilTheRouterIsChanged()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.BACKUP_BRIDGE;
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		DeviceTargetV2 target = Target(lab);

		try
		{
			// Act
			ConfigBackupResultV2 first = await BackupAsync(host, target, previousSha256: null, includeText: true, cancellationToken);
			ConfigBackupResultV2 second = await BackupAsync(host, target, first.Sha256, includeText: true, cancellationToken);
			string? created = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge}"], token);
					return await MikroTikNode.FlagsAsync(session, bridge, token);
				},
				cancellationToken);
			ConfigBackupResultV2 third = await BackupAsync(host, target, first.Sha256, includeText: false, cancellationToken);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
			ConfigBackupResultV2 restored = await BackupAsync(host, target, first.Sha256, includeText: false, cancellationToken);

			// Assert
			string[] firstLines = LinesOf(Assert.Single(first.Snapshots).Text);
			string[] secondLines = LinesOf(Assert.Single(second.Snapshots).Text);
			string firstHeader = Assert.Single(firstLines, static line => Regex.IsMatch(line, @"^# \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} by RouterOS ", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
			string secondHeader = Assert.Single(secondLines, static line => Regex.IsMatch(line, @"^# \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} by RouterOS ", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)));
			Assert.False(string.IsNullOrEmpty(first.Sha256));
			Assert.NotEqual(firstHeader, secondHeader);
			Assert.Equal(1, firstLines.Count(static line => line.StartsWith("# system id = ", StringComparison.Ordinal)));
			Assert.Equal(first.Sha256, second.Sha256);
			Assert.False(second.Changed);
			Assert.Equal("R", created);
			Assert.NotEqual(first.Sha256, third.Sha256);
			Assert.True(third.Changed);
			Assert.Equal(first.Sha256, restored.Sha256);
			Assert.False(restored.Changed);
		}
		finally
		{
			NoteLogins("Backup", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
		}
	}

	#endregion

	#region Port down

	/// <summary>
	/// Verifies a running bridge, the loopback and an interface the router does not have in one status read: the bridge and <c>lo</c> run, so the orchestration reports <c>AlreadyUp</c> for both with remediation requested and pushes
	/// nothing; the name RouterOS has no interface for prints nothing at all, which the profile reads as <c>NotFound</c>.
	/// </summary>
	[Fact]
	public async Task PortDown_WithARunningBridgeTheLoopbackAndAMissingInterface_ClassifiesEachAndChangesNothing()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.UP_BRIDGE;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge}"], token);
					_ = await MikroTikNode.WaitForFlagsAsync(session, bridge, "R", _settles, token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [bridge, "lo", MikroTikLab.MISSING_INTERFACE], PortDownActions.DiagnoseAndRemediate), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, bridge, token));
				},
				cancellationToken);

			// Assert
			Assert.Equal(3, result.Interfaces.Count);
			Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[0].InitialState, result.Interfaces[0].Outcome));
			Assert.Equal((PortState.Up, PortDownOutcome.AlreadyUp), (result.Interfaces[1].InitialState, result.Interfaces[1].Outcome));
			PortDownInterfaceResultV2 missing = result.Interfaces[2];
			Assert.Equal(PortState.NotFound, missing.InitialState);
			Assert.Equal(PortDownOutcome.NotFound, missing.Outcome);
			Assert.Null(missing.Diagnostics);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal("R", flags);
		}
		finally
		{
			NoteLogins("PortDown (up, loopback, missing)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
		}
	}

	/// <summary>
	/// Verifies a bridge an operator disabled against the real router: RouterOS flags it <c>X</c>, the classifier calls it administratively down, and with remediation requested the orchestration leaves it alone
	/// (<c>SkippedAdminDown</c>, no push, the diagnostics read), so the bridge is still disabled afterwards.
	/// </summary>
	[Fact]
	public async Task PortDown_WithADisabledBridge_SkipsItAndLeavesItDisabled()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.ADMIN_DOWN_BRIDGE;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge} disabled=yes"], token);
					_ = await MikroTikNode.WaitForFlagsAsync(session, bridge, "X", _settles, token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [bridge], PortDownActions.DiagnoseAndRemediate), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, bridge, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.AdminDown, port.InitialState);
			Assert.Equal(PortDownOutcome.SkippedAdminDown, port.Outcome);
			Assert.Equal(0, port.BounceAttempts);
			Assert.Equal(2, port.Diagnostics!.Count);
			Assert.All(port.Diagnostics, static diagnostic => Assert.True(diagnostic.IsSuccess(), $"{diagnostic.ErrorCode} {diagnostic.Error}"));
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal("X", flags);
		}
		finally
		{
			NoteLogins("PortDown (disabled bridge)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveBridge(bridge));
		}
	}

	/// <summary>
	/// Verifies the built-in deny list on a REAL operationally down interface. The loopback <c>lo</c> runs, so it never reaches the policy; this test creates an EoIP tunnel named <c>tunnel7</c>, which is enabled and never runs, and whose
	/// name is a tunnel interface of the deny list. The orchestration classifies it as operationally down, reads the diagnostics, reports <c>SkippedByPolicy</c> and pushes nothing, with no deny pattern in the request.
	/// </summary>
	[Fact]
	public async Task PortDown_WithADownTunnelNamedLikeATunnelInterface_IsSkippedByTheBuiltInDenyList()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.PROTECTED_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.PROTECTED_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.DiagnoseAndRemediate), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 blocked = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, blocked.InitialState);
			Assert.Equal(PortDownOutcome.SkippedByPolicy, blocked.Outcome);
			Assert.Equal(0, blocked.BounceAttempts);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (protected tunnel)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>
	/// Verifies diagnose-only against a tunnel that is enabled and never runs: the status line has neither the <c>R</c> nor the <c>X</c> flag, the classifier calls it operationally down, the two diagnostic commands run and print the
	/// interface, and nothing on the router changes (the tunnel is still enabled and not running).
	/// </summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_ClassifiesATunnelThatDoesNotRunAndRunsTheRealDiagnostics()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.DIAGNOSE_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.DIAGNOSE_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.Diagnose), token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.Diagnosed, port.Outcome);
			Assert.Equal(2, port.Diagnostics!.Count);
			Assert.All(port.Diagnostics, diagnostic =>
			{
				Assert.True(diagnostic.IsSuccess(), $"{diagnostic.ErrorCode} {diagnostic.Error}");
				Assert.Contains(tunnel, diagnostic.Output, StringComparison.Ordinal);
			});
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (diagnose only)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>Verifies the dry run against a tunnel that does not run: the orchestration plans the real bounce (<c>/interface disable</c>, then <c>/interface enable</c>) and changes nothing on the router.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceCommandsWithoutTouchingTheRouter()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.PLANNED_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.PLANNED_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.DiagnoseAndRemediate) with { DryRun = true }, token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);

			// Assert
			PortDownInterfaceResultV2 planned = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, planned.InitialState);
			Assert.Equal(PortDownOutcome.Planned, planned.Outcome);
			Assert.Equal([$"/interface disable {tunnel}", $"/interface enable {tunnel}"], planned.PlannedCommands);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Empty(history.ChildInstanceIds);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (dry run)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>
	/// Verifies a bounce that cannot help against the real router: the tunnel never runs, so after the real <c>/interface disable</c> and <c>/interface enable</c> pushes it is still not running and the orchestration reports
	/// <c>StillDown</c> after the one attempt it was given. The tunnel is left enabled (no <c>X</c> flag), not disabled.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenTheTunnelNeverRuns_RunsTheBounceAndReportsStillDown()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string tunnel = MikroTikLab.STILL_DOWN_TUNNEL;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			(PortDownResultV2 result, OrchestrationState state, string? flags) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [MikroTikNode.AddTunnel(tunnel, MikroTikLab.STILL_DOWN_TUNNEL_ID)], token);
					(PortDownResultV2 run, OrchestrationState runState) = await RunPortDownAsync(host, PortDownInput(Target(lab), [tunnel], PortDownActions.DiagnoseAndRemediate) with { RecoveryInterval = TimeSpan.FromSeconds(10), RecoveryTimeout = TimeSpan.FromSeconds(30) }, token);
					return (run, runState, await MikroTikNode.FlagsAsync(session, tunnel, token));
				},
				cancellationToken);
			Note($"PortDown remediation (StillDown) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			// Assert
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.True(port.Outcome == PortDownOutcome.StillDown, $"{port.Outcome} {port.ErrorCode}: {port.Error}");
			Assert.Equal(1, port.BounceAttempts);
			Assert.Equal(PortState.OperDown, port.FinalState);
			ClabHistory history = (await host.GetHistoryAsync(state.OrchestrationInstance.InstanceId))!;
			Assert.Equal(2, history.ChildInstanceIds.Count);
			Assert.Equal(string.Empty, flags);
		}
		finally
		{
			NoteLogins("PortDown (still down)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveTunnel(tunnel));
		}
	}

	/// <summary>
	/// Verifies a REAL recovery: a VLAN on a disabled bridge does not run, the orchestration disables it (the shutdown push) and, while it waits out the bounce delay, a second client enables the bridge; the
	/// <c>/interface enable</c> that follows brings the VLAN up, now that its bridge runs, and the orchestration reports <c>Restored</c>. The bridge is enabled on a session opened before the orchestration started, as soon as the shutdown push has
	/// finished in the orchestration's history (the VLAN shows <c>X</c> by then), not after a sleep.
	/// </summary>
	[Fact]
	public async Task PortDown_WhenTheBridgeOfTheVlanIsEnabledDuringTheBounce_ReportsRestored()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string bridge = MikroTikLab.RESTORED_BRIDGE;
		const string vlan = MikroTikLab.RESTORED_VLAN;
		using MikroTikNode node = MikroTikNode.Create(lab, labFixture.Password);
		await using NetTillerWorkerHost host = await StartHostAsync(lab, cancellationToken);
		PortDownInputV2 input = PortDownInput(Target(lab), [vlan], PortDownActions.DiagnoseAndRemediate) with { BounceDelay = TimeSpan.FromSeconds(10), RecoveryTimeout = TimeSpan.FromSeconds(120) };

		try
		{
			// Act
			Stopwatch stopwatch = Stopwatch.StartNew();
			(OrchestrationState state, PortDownResultV2? result, string? before, string? during, string? vlanAfter, string? bridgeAfter) = await node.UseSessionAsync(
				async (session, token) =>
				{
					await MikroTikNode.SendAsync(session, [$"/interface bridge add name={bridge} disabled=yes", $"/interface vlan add name={vlan} vlan-id=10 interface={bridge}"], token);
					string? flagsBefore = await MikroTikNode.WaitForFlagsAsync(session, vlan, string.Empty, _settles, token);
					OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION, input);

					// The shutdown push has finished and verified the VLAN as disabled: the bridge comes up on the session that was open all along.
					_ = await host.WaitForHistoryAsync(
						instance.InstanceId,
						static history => history.ChildrenFinished(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME) >= 1,
						TimeSpan.FromMinutes(3),
						"the shutdown push to finish",
						token);
					string? flagsDuring = await MikroTikNode.FlagsAsync(session, vlan, token);
					await MikroTikNode.SendAsync(session, [$"/interface enable {bridge}"], token);
					Note($"The bridge was enabled {stopwatch.Elapsed.TotalSeconds:F1} s after the start.");

					(OrchestrationState finished, PortDownResultV2? run) = await host.WaitAsync<PortDownResultV2>(instance, cancellationToken: token);
					return (finished, run, flagsBefore, flagsDuring, await MikroTikNode.FlagsAsync(session, vlan, token), await MikroTikNode.FlagsAsync(session, bridge, token));
				},
				cancellationToken);
			Note($"PortDown remediation (Restored) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			// Assert
			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{result.ErrorCode}: {result.Error}");
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(string.Empty, before);
			Assert.Equal("X", during);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.True(port.Outcome == PortDownOutcome.Restored, $"{port.Outcome} {port.ErrorCode}: {port.Error}");
			Assert.Equal(1, port.BounceAttempts);
			Assert.Equal(PortState.Up, port.FinalState);
			Assert.Equal("R", vlanAfter);
			Assert.Equal("R", bridgeAfter);
		}
		finally
		{
			NoteLogins("PortDown (restored)", host, node);
			await node.RestoreAsync(MikroTikNode.RemoveVlan(vlan), MikroTikNode.RemoveBridge(bridge));
		}
	}

	#endregion
}
