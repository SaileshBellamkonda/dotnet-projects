// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The <c>vyos</c> driver, the configuration workflows and the PortDown workflow against a REAL VyOS (2026.03, the stream image) deployed by containerlab, with an Alpine peer on the other end of
/// the data links. Nothing here is scripted: the text the driver reads is what VyOS prints, so these tests find the places where the driver's assumptions differ from the device.
/// </summary>
/// <remarks>
/// <para>
/// The lab is <see cref="VyosLab"/> (one deployment for the class; the tests skip when no Docker engine answers or when the image cannot be pulled, and fail when the lab cannot be brought up). The device
/// is shared, so each test touches only what it owns (a description on the loopback, a service of its own, one data link) and puts the configuration back in a <c>finally</c>. The VyOS password is the
/// kind's fixed <c>admin</c>, which is part of ordinary output (<c>admin@n1</c>), so the host's secrecy scan is switched off for these domains and the tests look for their own distinctive secrets by hand.
/// </para>
/// <para>
/// Facts of the real device that shape the tests (all verified live): a rejected <c>set</c> prints <c>Configuration path: [x] is not valid</c> / <c>Set failed</c>; some lines are only rejected at commit; the candidate
/// is private to the CLI session and a session that goes away takes its commit with it (a commit that is still running when the SSH connection drops is ABORTED unless it is already applied: a slow
/// pre-commit hook is cut off, a slow post-commit hook is not); a successful <c>save</c> prints nothing and a failed one prints a line of error text; a session costs about two seconds (connect 1.8 s, close 0.2 s on a quiet box).
/// </para>
/// </remarks>
[Trait("Category", "ContainerLab")]
[Trait("Lab", "VyOS")]
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class VyosContainerLabTests(VyosLab labFixture) : IClassFixture<VyosLab>
{
	private const string LOOPBACK_DESCRIPTION = "interfaces loopback lo description";

	private static readonly TimeSpan _patient = TimeSpan.FromMinutes(6);

	/// <summary>Records the image that really ran, because <c>:latest</c> moves.</summary>
	[Fact]
	public async Task Lab_RecordsTheImageThatRan()
	{
		_ = await labFixture.RequireAsync();

		Note($"VyOS image: {labFixture.ImageDescription}");
		Assert.False(string.IsNullOrWhiteSpace(labFixture.ImageDescription));
	}

	/// <summary>A rejected <c>set</c> line is detected with the real text, the push stops at it, and the running configuration is unchanged.</summary>
	[Fact]
	public async Task Send_InvalidSetLine_IsDetected()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-invalid-set";

		ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);

		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => node.Client.SendConfigAsync(node.Target, [$"set {LOOPBACK_DESCRIPTION} {description}", "set bogus path", "set never sent"], new ConfigOptions { CommitAfter = true }, cancellationToken));

		Assert.Equal("set bogus path", exception.Command);
		Assert.Equal(1, exception.LineIndex);
		Assert.Contains("Configuration path: [bogus] is not valid", exception.Output, StringComparison.Ordinal);
		Assert.Contains("Set failed", exception.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("bogus", exception.Message, StringComparison.Ordinal);

		// The valid line before the rejected one was staged in a candidate that went away with the session: nothing was committed.
		ConfigSnapshot after = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
		Assert.Equal(before.Sha256, after.Sha256);
		Assert.DoesNotContain(description, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
	}

	/// <summary>
	/// The hash of the running configuration is the same before and after a <c>save</c>: nothing the device prints for the saved configuration differs from the unsaved one (no volatile line needs a normalization rule).
	/// </summary>
	[Fact]
	public async Task Backup_HashStable_AcrossSave()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-backup-save";

		try
		{
			_ = await node.CommitAsync([$"set {LOOPBACK_DESCRIPTION} {description}"], save: false, cancellationToken);
			Assert.DoesNotContain(description, await node.ReadConfigBootAsync(cancellationToken), StringComparison.Ordinal);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);

			ConfigBackupResultV2 first = await BackupAsync(host, lab, includeText: false, previousSha256: null, cancellationToken);
			Assert.Equal(DeviceOutcome.Succeeded, first.Outcome);
			Assert.False(string.IsNullOrEmpty(first.Sha256));

			// A save with nothing staged: the same call the Config/Save step makes.
			ConfigResult saved = await node.Client.SendConfigAsync(node.Target, [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, cancellationToken);
			Assert.True(saved.Saved);
			Assert.Contains(description, await node.ReadConfigBootAsync(cancellationToken), StringComparison.Ordinal);

			ConfigBackupResultV2 second = await BackupAsync(host, lab, includeText: false, previousSha256: first.Sha256, cancellationToken);
			Assert.Equal(first.Sha256, second.Sha256);
			Assert.False(second.Changed);
		}
		finally
		{
			await node.RestoreAsync(save: true, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// The secrets of a real VyOS configuration do not survive the backup: an SNMP community and trap-target community (VyOS prints both in clear), a BGP neighbor password and a local user's plaintext
	/// password (VyOS masks both itself). What VyOS masked stays as it printed; what it did not mask is redacted by NetTiller.
	/// </summary>
	[Fact]
	public async Task Backup_Redacts_Secrets()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		string[] secrets = ["NtSnmpCommunityA7", "NtTrapCommunityB8", "NtBgpPasswordC9", "NtUserPasswordD1"];

		try
		{
			_ = await node.CommitAsync(
				[
					$"set service snmp community {secrets[0]} authorization ro",
					$"set service snmp trap-target 192.0.2.5 community {secrets[1]}",
					"set protocols bgp system-as 65001",
					"set protocols bgp neighbor 192.0.2.9 remote-as 65002",
					$"set protocols bgp neighbor 192.0.2.9 password {secrets[2]}",
					$"set system login user npredact authentication plaintext-password {secrets[3]}",
				],
				save: false,
				cancellationToken);

			// What the device prints to start with: the SNMP communities in clear, the BGP and user passwords already masked by VyOS itself.
			string raw = (await node.Client.SendCommandAsync(node.Target, "show configuration", null, cancellationToken)).Output;
			Assert.Contains(secrets[1], raw, StringComparison.Ordinal);
			Assert.DoesNotContain(secrets[2], raw, StringComparison.Ordinal);
			Assert.DoesNotContain(secrets[3], raw, StringComparison.Ordinal);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigBackupInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT)) { IncludeText = true };
			WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_VERSION, input);
			(WorkflowSnapshot state, ConfigBackupResultV2? result) = await host.WaitAsync<ConfigBackupResultV2>(instance, _patient, cancellationToken);

			AssertCompleted(state);
			Assert.NotNull(result);
			ConfigBackupSnapshotV2 snapshot = Assert.Single(result!.Snapshots);
			string text = snapshot.Text ?? string.Empty;
			Assert.NotEmpty(text);
			Note($"Redacted backup text:{Environment.NewLine}{text}");

			// The domain's own secret scan is off (the VyOS password is part of ordinary output), so the distinctive secrets are looked for here: in the text, the workflow's output and every history.
			IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)> tree = await host.GetTreeAsync(instance.InstanceId, TestContext.Current.CancellationToken);
			foreach (string secret in secrets)
			{
				Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
				Assert.DoesNotContain(secret, state.Output ?? string.Empty, StringComparison.Ordinal);
				foreach ((WorkflowSnapshot node2, WorkflowHistory history) in tree)
				{
					Assert.DoesNotContain(secret, history.Json, StringComparison.Ordinal);
					Assert.DoesNotContain(secret, node2.Output ?? string.Empty, StringComparison.Ordinal);
				}
			}

			// What VyOS masked itself is left exactly as it printed.
			Assert.Contains("password ****************", text, StringComparison.Ordinal);
			Assert.Contains("encrypted-password ****************", text, StringComparison.Ordinal);
			Assert.DoesNotContain(ClabSecretScan.PRIVATE_KEY_MARKER, text, StringComparison.Ordinal);
		}
		finally
		{
			await node.RestoreAsync(save: false, "delete service snmp", "delete protocols bgp", "delete system login user npredact");
		}
	}

	/// <summary>Autodetection finds a real VyOS: the <c>vyos</c> signature outranks <c>linux</c>, and because it stops detection at once, <c>uname -a</c> is never sent.</summary>
	[Fact]
	public async Task Detect_ReportsVyos()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab, static options => options.DeviceType = null);
		DeviceTarget target = node.Target with { DeviceType = null };

		Stopwatch stopwatch = Stopwatch.StartNew();
		DeviceTypeDetectionResult result = await node.Client.DetectDeviceTypeAsync(target, null, cancellationToken);
		Note($"Detection: best={result.BestMatch} accuracy={result.BestAccuracy} candidates=[{string.Join(", ", result.Candidates.Select(static c => $"{c.DeviceType}:{c.Accuracy}"))}] in {stopwatch.Elapsed.TotalSeconds:F1} s.");

		Assert.Equal("vyos", result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);

		// The linux row (95) scores a VyOS shell too, but only when "uname -a" is sent; a candidate list without it shows it was not.
		Assert.DoesNotContain(result.Candidates, static candidate => candidate.DeviceType == "linux");
	}

	/// <summary>
	/// A push with the default save mode really saves: the change is in <c>/config/config.boot</c> afterwards (the VyOS <c>save</c> prints nothing, and the driver takes that as a successful save).
	/// </summary>
	[Fact]
	public async Task CommitPush_SaveMode_Save_PersistsTheChange()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-save-mode";

		try
		{
			Assert.DoesNotContain(description, await node.ReadConfigBootAsync(cancellationToken), StringComparison.Ordinal);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {description}"])
				{
					CommitAfter = true,
					SaveMode = ConfigPushSaveMode.Save,
					Verify = new ConfigVerifyV2(["show configuration commands"], [$"{LOOPBACK_DESCRIPTION} '{description}'"]) { Timeout = TimeSpan.FromSeconds(20), Interval = TimeSpan.FromSeconds(3), MaxInterval = TimeSpan.FromSeconds(3) },
				});

			Stopwatch stopwatch = Stopwatch.StartNew();
			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input, cancellationToken);
			Note($"Push with commit, verify and save took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.Applied, result!.Outcome);
			Assert.True(result.Committed);
			Assert.True(result.Saved);

			string configBoot = await node.ReadConfigBootAsync(cancellationToken);
			Assert.Contains($"description \"{description}\"", configBoot, StringComparison.Ordinal);

			// The device's own comparison of the working configuration with the saved one agrees.
			string compareSaved = await node.Client.ExecuteAsync(
				node.Target,
				async (session, token) =>
				{
					_ = await session.EnterConfigModeAsync(null, token);
					CommandResult compare = await session.SendCommandAsync("compare saved", null, token);
					_ = await session.ExitConfigModeAsync(token);
					return compare.Output;
				},
				cancellationToken);
			Assert.Contains("No changes between working and saved configurations", compareSaved, StringComparison.Ordinal);

			// A save with the file already saved still works (the second reply is the same silence).
			ConfigResult again = await node.Client.SendConfigAsync(node.Target, [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, cancellationToken);
			Assert.True(again.Saved);
		}
		finally
		{
			await node.RestoreAsync(save: true, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// A save the device cannot carry out (the file is made immutable from inside the node) is reported: the change is committed and in the running configuration, the push is not <see cref="ConfigPushOutcome.Applied"/>
	/// and says it was not saved, and <c>config.boot</c> does not hold the change.
	/// </summary>
	[Fact]
	public async Task CommitPush_SaveMode_Save_WhenTheFileCannotBeWritten_Fails()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-save-refused";

		try
		{
			await node.SetConfigBootImmutableAsync(immutable: true, cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {description}"]) { CommitAfter = true, SaveMode = ConfigPushSaveMode.Save });

			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input, cancellationToken);
			Note($"Refused save: outcome={result?.Outcome} errorCode={result?.ErrorCode} error={result?.Error} committed={result?.Committed} saved={result?.Saved}");

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.Failed, result!.Outcome);
			Assert.True(result.Committed);
			Assert.True(result.ChangeApplied);
			Assert.False(result.Saved);

			Assert.Contains(description, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
			Assert.DoesNotContain(description, await node.ReadConfigBootAsync(cancellationToken), StringComparison.Ordinal);
		}
		finally
		{
			await node.SetConfigBootImmutableAsync(immutable: false, CancellationToken.None);
			await node.RestoreAsync(save: true, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// Times what a session costs on a real VyOS: the connect (SSH handshake, login, banner, session preparation) and the close, separately, over several sessions, and a few operations inside one.
	/// The numbers go to the test output; the assertions only guard against an order of magnitude.
	/// </summary>
	[Fact]
	public async Task ConnectionTiming()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		NetTillerOptions options = VyosNode.LabOptions(lab);
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(copy => NetTillerWorkerHost.CopyOptions(options, copy)).UseSshProtocol(ssh => NetTillerWorkerHost.CopySshOptions(LabSshSettings.For(options), ssh));
		await using ServiceProvider provider = services.BuildServiceProvider();
		IDeviceSessionFactory factory = provider.GetRequiredService<IDeviceSessionFactory>();
		DeviceConnectionOptions connection = new()
		{
			Host = options.Host ?? throw new InvalidOperationException("The lab options of the VyOS node have no host."),
			Port = options.Port ?? ClabLabs.VYOS_SSH_PORT,
			DeviceType = ClabLabs.VYOS_DEVICE_TYPE,
			Username = options.Username,
			Password = options.Password,
			Transport = TransportDescriptor.ForSshLike(),
			ConnectionTimeout = options.ConnectionTimeout,
			ReadTimeout = options.ReadTimeout,
			SessionCloseTimeout = options.SessionCloseTimeout,
			DriverRegistry = provider.GetRequiredService<DeviceDriverRegistry>(),
		};

		List<double> connects = [];
		List<double> closes = [];
		List<double> commands = [];
		List<double> configEnters = [];
		for (int attempt = 0; attempt < 5; attempt++)
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			DeviceSession session = await factory.ConnectAsync(connection, cancellationToken);
			connects.Add(stopwatch.Elapsed.TotalSeconds);

			stopwatch.Restart();
			_ = await session.SendCommandAsync("show version", null, cancellationToken);
			commands.Add(stopwatch.Elapsed.TotalSeconds);

			stopwatch.Restart();
			_ = await session.EnterConfigModeAsync(null, cancellationToken);
			configEnters.Add(stopwatch.Elapsed.TotalSeconds);
			_ = await session.ExitConfigModeAsync(cancellationToken);

			stopwatch.Restart();
			await session.DisposeAsync();
			closes.Add(stopwatch.Elapsed.TotalSeconds);
		}

		Note($"VyOS session timing over {connects.Count} sessions (seconds): connect {Describe(connects)}; close {Describe(closes)}; show version {Describe(commands)}; configure {Describe(configEnters)}.");
		Assert.True(connects.Max() < 30, "A connect took 30 s or more.");
		Assert.True(closes.Max() < 30, "A close took 30 s or more.");
	}

	private static async Task<ConfigBackupResultV2> BackupAsync(NetTillerWorkerHost host, DeployedContainerLab lab, bool includeText, string? previousSha256, CancellationToken cancellationToken)
	{
		ConfigBackupInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT)) { IncludeText = includeText, PreviousSha256 = previousSha256 };
		(WorkflowSnapshot state, ConfigBackupResultV2? result) = await host.RunAsync<ConfigBackupInputV2, ConfigBackupResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_VERSION, input, cancellationToken);
		AssertCompleted(state);
		Assert.NotNull(result);
		return result!;
	}

	private static void AssertCompleted(WorkflowSnapshot state) =>
		Assert.True(state.Status == WorkflowStatus.Completed, $"The workflow ended as {state.Status}: {state.Output}");

	private static string Describe(List<double> seconds) =>
		string.Create(CultureInfo.InvariantCulture, $"min {seconds.Min():F2} / median {seconds.Order().ElementAt(seconds.Count / 2):F2} / max {seconds.Max():F2}");

	private static void Note(string message)
	{
		TestContext.Current.TestOutputHelper?.WriteLine(message);
		TestContext.Current.SendDiagnosticMessage(message);
	}
}
