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
public sealed class VyosContainerLabTests(VyosLab labFixture) : IClassFixture<VyosLab>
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
	/// The candidate of a CLI session is private to it: session A stages a line and stays open; session B (another client) commits meanwhile and commits nothing of A's; once A is gone the line is gone
	/// too. B commits while A is still connected, so this proves the device keeps the candidate private, not merely that NetTiller discards it when it leaves.
	/// </summary>
	[Fact]
	public async Task PrivateCandidate_DroppedOnDisconnect()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode nodeA = VyosNode.Create(lab);
		using VyosNode nodeB = VyosNode.Create(lab);
		const string descriptionA = "nt-private-a";
		const string descriptionB = "nt-private-b";

		try
		{
			(string compareInA, string emptyCommit, ConfigResult commitInB, string runningDuring) = await nodeA.Client.ExecuteAsync(
				nodeA.Target,
				async (session, token) =>
				{
					_ = await session.SendConfigAsync([$"set {LOOPBACK_DESCRIPTION} {descriptionA}"], null, token);

					// Session B, meanwhile: first a commit with nothing staged (a raw session; NetTiller refuses a commit-only call on a private-candidate platform), then a commit of a line of its own.
					string empty = await nodeB.Client.ExecuteAsync(nodeB.Target, (sessionB, tokenB) => sessionB.CommitAsync(null, tokenB), token);
					ConfigResult commit = await nodeB.Client.SendConfigAsync(nodeB.Target, [$"set {LOOPBACK_DESCRIPTION} {descriptionB}"], new ConfigOptions { CommitAfter = true }, token);
					string running = await nodeB.ReadRunningCommandsAsync(token);
					CommandResult compare = await session.SendCommandAsync("compare", null, token);
					return (compare.Output, empty, commit, running);
				},
				cancellationToken);

			Note($"Session B's commit with nothing staged printed: {emptyCommit.Replace("\r", string.Empty, StringComparison.Ordinal).Trim()}");
			Note($"Session A's compare after B's commit: {compareInA.Replace("\r", string.Empty, StringComparison.Ordinal).Trim()}");

			// A staged its line and stayed connected; B committed its own: the running configuration holds B's line and nothing of A's, and A still holds its own staged line.
			Assert.DoesNotContain(descriptionA, emptyCommit, StringComparison.Ordinal);
			Assert.True(commitInB.Committed);
			Assert.DoesNotContain(descriptionA, commitInB.Output, StringComparison.Ordinal);
			Assert.Contains(descriptionB, runningDuring, StringComparison.Ordinal);
			Assert.DoesNotContain(descriptionA, runningDuring, StringComparison.Ordinal);
			Assert.Contains(descriptionA, compareInA, StringComparison.Ordinal);

			// Session A is gone: its staged line did not survive it, and B's commit is still the running state.
			string runningAfter = await nodeB.ReadRunningCommandsAsync(cancellationToken);
			Assert.DoesNotContain(descriptionA, runningAfter, StringComparison.Ordinal);
			Assert.Contains(descriptionB, runningAfter, StringComparison.Ordinal);
		}
		finally
		{
			await nodeB.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// A commit whose reply never comes in time (a post-commit hook holds the prompt for 30 s after the commit is applied): the Core client raises <see cref="DeviceCommitOutcomeUnknownException"/>; the
	/// push workflow's apply step fails with <c>CommitOutcomeUnknown</c>, the workflow reads the device back, finds the change and ends <see cref="ConfigPushOutcome.Applied"/>.
	/// </summary>
	[Fact]
	public async Task CommitOutcomeUnknown_Reconciles()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string firstDescription = "nt-unknown-core";
		const string secondDescription = "nt-unknown-o6";

		try
		{
			await node.InstallHookAsync(VyosNode.POST_HOOK_DIRECTORY, sleepSeconds: 30, cancellationToken);

			// The Core client: the 5 s the caller allows pass, the session is dropped, and the outcome is unknown (the hook runs after the commit was applied, so it did land).
			Stopwatch stopwatch = Stopwatch.StartNew();
			DeviceCommitOutcomeUnknownException unknown = await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
				() => node.Client.SendConfigAsync(node.Target, [$"set {LOOPBACK_DESCRIPTION} {firstDescription}"], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(5) }, cancellationToken));
			Note($"Core client: DeviceCommitOutcomeUnknownException after {stopwatch.Elapsed.TotalSeconds:F1} s (CommitConfirmed={unknown.CommitConfirmed}).");
			Assert.False(unknown.CommitConfirmed);
			Assert.Contains(firstDescription, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);

			// The workflow: the same condition through the step.
			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {secondDescription}"])
				{
					CommitAfter = true,
					CommitTimeout = TimeSpan.FromSeconds(5),
					SaveMode = ConfigPushSaveMode.None,
					CommitReconcileTimeout = TimeSpan.FromSeconds(120),
					Verify = new ConfigVerifyV2(["show configuration commands"], [$"{LOOPBACK_DESCRIPTION} '{secondDescription}'"]) { Timeout = TimeSpan.FromSeconds(30), Interval = TimeSpan.FromSeconds(3), MaxInterval = TimeSpan.FromSeconds(6) },
				});

			stopwatch.Restart();
			WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input);
			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.WaitAsync<ConfigPushResultV2>(instance, _patient, cancellationToken);
			Note($"O6 push with an unconfirmed commit took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.Applied, result!.Outcome);
			Assert.True(result.CommitReconciled);
			Assert.True(result.ChangeApplied);
			Assert.True(result.Committed);
			Assert.NotEqual(result.BeforeSha256, result.AfterSha256);

			// The step-level fact: the apply step failed with CommitOutcomeUnknown (the workflow then read the device back).
			WorkflowHistory history = (await host.GetTreeAsync(instance.InstanceId, TestContext.Current.CancellationToken))[0].History;
			Assert.Contains(history.Entries, entry => entry.Type == WorkflowHistory.TASK_FAILED && entry.Reason?.Contains(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, StringComparison.Ordinal) == true);
			Assert.Contains(secondDescription, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
		}
		finally
		{
			await node.RemoveHookAsync();
			await node.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// The other side of the same timeout: a slow PRE-commit hook. The commit has not been applied when the client gives up, the session is dropped, and VyOS aborts a commit that is still running when its
	/// SSH connection ends, so the change never lands. The workflow reads the device back until its window ends and reports <see cref="ConfigPushOutcome.NotApplied"/>, not <see cref="ConfigPushOutcome.Applied"/>.
	/// </summary>
	[Fact]
	public async Task CommitOutcomeUnknown_PreHookCutOff_ReconcilesToNotApplied()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-prehook-cut";

		try
		{
			await node.InstallHookAsync(VyosNode.PRE_HOOK_DIRECTORY, sleepSeconds: 120, cancellationToken);
			ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {description}"])
				{
					CommitAfter = true,
					CommitTimeout = TimeSpan.FromSeconds(5),
					SaveMode = ConfigPushSaveMode.None,
					CommitReconcileTimeout = TimeSpan.FromSeconds(25),
					Verify = new ConfigVerifyV2(["show configuration commands"], [$"{LOOPBACK_DESCRIPTION} '{description}'"]) { Timeout = TimeSpan.FromSeconds(20), Interval = TimeSpan.FromSeconds(4), MaxInterval = TimeSpan.FromSeconds(6) },
				});

			Stopwatch stopwatch = Stopwatch.StartNew();
			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input, cancellationToken);
			Note($"O6 push whose pre-commit hook outlived the client took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.NotApplied, result!.Outcome);
			Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
			Assert.True(result.CommitReconciled);
			Assert.False(result.ChangeApplied);

			// Long after the client gave up the commit is still not there: it was cut off with the session, not merely slow.
			ConfigSnapshot after = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
			Assert.Equal(before.Sha256, after.Sha256);
			Assert.DoesNotContain(description, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
		}
		finally
		{
			await node.RemoveHookAsync();
			await node.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
	}

	/// <summary>
	/// A push whose verification never passes is rolled back: the rollback commands are committed and the running configuration afterwards is the one from before the push (same hash).
	/// </summary>
	[Fact]
	public async Task CommitPush_VerifyFails_RollsBack()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		using VyosNode node = VyosNode.Create(lab);
		const string description = "nt-verify-fails";

		try
		{
			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			ConfigPushInputV2 input = new(
				ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT),
				new ConfigChangeV2([$"set {LOOPBACK_DESCRIPTION} {description}"])
				{
					CommitAfter = true,
					SaveMode = ConfigPushSaveMode.None,
					RollbackCommands = [$"delete {LOOPBACK_DESCRIPTION}"],
					Verify = new ConfigVerifyV2(["show configuration commands"], ["this text is never in the configuration"]) { Timeout = TimeSpan.FromSeconds(6), Interval = TimeSpan.FromSeconds(3), MaxInterval = TimeSpan.FromSeconds(3) },
				});

			(WorkflowSnapshot state, ConfigPushResultV2? result) = await host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_VERSION, input, cancellationToken);

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(ConfigPushOutcome.RolledBack, result!.Outcome);
			Assert.True(result.RollbackAttempted);
			Assert.True(result.VerifyAttempts >= 1);
			Assert.NotNull(result.BeforeSha256);
			Assert.Equal(result.BeforeSha256, result.AfterSha256);

			// The device itself agrees: the change is gone from the running configuration.
			Assert.DoesNotContain(description, await node.ReadRunningCommandsAsync(cancellationToken), StringComparison.Ordinal);
			ConfigBackupResultV2 backup = await BackupAsync(host, lab, includeText: false, previousSha256: null, cancellationToken);
			Assert.Equal(result.BeforeSha256, backup.Sha256);
		}
		finally
		{
			await node.RestoreAsync(save: false, $"delete {LOOPBACK_DESCRIPTION}");
		}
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

	/// <summary>The peer is down: the real <c>show interfaces ethernet</c> of a veth without carrier is read as operationally down, diagnosed with the catalog's four commands, and nothing on the device changes.</summary>
	[Fact]
	public async Task PortDown_RealVyos_Diagnosed()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.DIAGNOSE_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		try
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: false, cancellationToken);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);
			ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName]) { Actions = PortDownActions.Diagnose };

			(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);

			AssertCompleted(state);
			Assert.NotNull(result);
			Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
			PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.Diagnosed, port.Outcome);
			Assert.NotNull(port.Diagnostics);
			foreach (DeviceCommandResultV2 diagnostic in port.Diagnostics!)
			{
				Note($"Diagnostic `{diagnostic.Command}` (error={diagnostic.ErrorCode ?? "none"}): {(diagnostic.Output ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal).Trim()}");
			}

			Assert.Equal(4, port.Diagnostics.Count);

			// Diagnosis changes nothing.
			ConfigSnapshot after = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
			Assert.Equal(before.Sha256, after.Sha256);
		}
		finally
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, CancellationToken.None);
		}
	}

	/// <summary>
	/// The type is not given and the domain has none: the workflow autodetects it on the real device (the <c>vyos</c> signature), uses the VyOS port profile, and the result says the type was detected.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_AutodetectsTheDriver()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.DIAGNOSE_INTERFACE;

		NetTillerOptions options = VyosNode.LabOptions(lab);
		options.DeviceType = null;
		NetTillerDomain domain = new(null, options) { ScannedSecrets = [] };
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
		PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, deviceType: null, ClabLabs.VYOS_SSH_PORT), [interfaceName]) { Actions = PortDownActions.Diagnose };

		(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(result);
		Assert.Equal(DeviceOutcome.Succeeded, result!.Outcome);
		Assert.Equal(ClabLabs.VYOS_DEVICE_TYPE, result.DeviceType);
		Assert.True(result.DeviceTypeDetected);
		PortDownInterfaceResultV2 port = Assert.Single(result.Interfaces);
		Assert.Equal(PortDownOutcome.AlreadyUp, port.Outcome);
		Assert.Equal(PortState.Up, port.InitialState);
	}

	/// <summary>
	/// An interface the router does not have: VyOS answers <c>show interfaces ethernet eth9</c> with NOTHING (no <c>does not exist</c>), so the state is unknown, not "not found" as the catalog expects. With remediation the
	/// workflow cannot verify anything and reports <see cref="PortDownOutcome.Unverifiable"/>; it changes nothing.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_MissingInterface_IsUnverifiable()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.MISSING_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		ConfigSnapshot before = await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken);
		NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
		await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
		PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName])
		{
			Actions = PortDownActions.DiagnoseAndRemediate,
			AllowPatterns = [$"^{interfaceName}$"],
		};

		(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);

		AssertCompleted(state);
		Assert.NotNull(result);
		PortDownInterfaceResultV2 port = Assert.Single(result!.Interfaces);
		Note($"Missing interface: initial={port.InitialState} outcome={port.Outcome}");
		Assert.Equal(PortState.Unknown, port.InitialState);
		Assert.Equal(PortDownOutcome.Unverifiable, port.Outcome);
		Assert.Equal(0, port.BounceAttempts);
		Assert.Equal(before.Sha256, (await node.Client.GetConfigAsync(node.Target, ConfigSource.Running, cancellationToken)).Sha256);
	}

	/// <summary>
	/// Remediation against a peer that stays down: the real shutdown and no-shutdown commits (<c>set/delete interfaces ethernet ethN disable</c>, committed and saved) run on the veth, the interface is administratively up
	/// again afterwards, and the workflow correctly reports <see cref="PortDownOutcome.StillDown"/>.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_StillDown_WhenThePeerStaysDown()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.STILL_DOWN_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		try
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: false, cancellationToken);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName])
			{
				Actions = PortDownActions.DiagnoseAndRemediate,
				AllowPatterns = [$"^{interfaceName}$"],
				HoldDown = TimeSpan.Zero,
				BounceDelay = TimeSpan.FromSeconds(1),
				MaxBounceAttempts = 1,
				RecoveryInterval = TimeSpan.FromSeconds(3),
				RecoveryTimeout = TimeSpan.FromSeconds(10),
				StabilizationPeriod = TimeSpan.Zero,
			};

			Stopwatch stopwatch = Stopwatch.StartNew();
			(WorkflowSnapshot state, PortDownResultV2? result) = await host.RunAsync<PortDownInputV2, PortDownResultV2>(
				NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input, cancellationToken);
			Note($"PortDown remediation (StillDown) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			PortDownInterfaceResultV2 port = Assert.Single(result!.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.StillDown, port.Outcome);
			Assert.Equal(1, port.BounceAttempts);

			// The bounce ended with the interface enabled again (no "disable" left), still without carrier because the peer is down.
			string running = await node.ReadRunningCommandsAsync(cancellationToken);
			Assert.DoesNotContain($"interfaces ethernet {interfaceName} disable", running, StringComparison.Ordinal);
			string show = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);
			Assert.Matches(ClabLabs.INTERFACE_ADMIN_UP, show);
		}
		finally
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, CancellationToken.None);
			await node.RestoreAsync(save: true, $"delete interfaces ethernet {interfaceName}");
		}
	}

	/// <summary>
	/// Remediation while the peer comes back during recovery: the workflow bounces the port with real commits, the peer is brought up after the bounce, and the next status read finds the carrier:
	/// <see cref="PortDownOutcome.Restored"/>.
	/// </summary>
	[Fact]
	public async Task PortDown_RealVyos_Restored_WhenThePeerComesBackDuringRecovery()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		const string interfaceName = VyosLab.RESTORED_INTERFACE;
		using VyosNode node = VyosNode.Create(lab);

		try
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: false, cancellationToken);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_NO_CARRIER, cancellationToken: cancellationToken);

			NetTillerDomain domain = new(null, VyosNode.LabOptions(lab)) { ScannedSecrets = [] };
			await using NetTillerWorkerHost host = await NetTillerWorkerHost.StartAsync([domain], cancellationToken: cancellationToken);
			PortDownInputV2 input = new(ClabLabs.Target(lab, VyosLab.NODE, ClabLabs.VYOS_DEVICE_TYPE, ClabLabs.VYOS_SSH_PORT), [interfaceName])
			{
				Actions = PortDownActions.DiagnoseAndRemediate,
				AllowPatterns = [$"^{interfaceName}$"],
				HoldDown = TimeSpan.Zero,
				BounceDelay = TimeSpan.FromSeconds(1),
				MaxBounceAttempts = 1,
				RecoveryInterval = TimeSpan.FromSeconds(3),
				RecoveryTimeout = TimeSpan.FromSeconds(120),
				StabilizationPeriod = TimeSpan.Zero,
			};

			Stopwatch stopwatch = Stopwatch.StartNew();
			WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input);

			// Both child pushes (shutdown, then no-shutdown) have finished: the workflow is now polling the port. The peer comes back.
			_ = await host.WaitForHistoryAsync(
				instance.InstanceId,
				static history => history.ChildrenFinished(NetTillerWorkflowConstants.WORKFLOW_CONFIG_PUSH_NAME) >= 2,
				_patient,
				"the shutdown and no-shutdown pushes to finish",
				cancellationToken);
			Note($"Both pushes finished after {stopwatch.Elapsed.TotalSeconds:F1} s; bringing the peer up.");
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, cancellationToken);

			(WorkflowSnapshot state, PortDownResultV2? result) = await host.WaitAsync<PortDownResultV2>(instance, _patient, cancellationToken);
			Note($"PortDown remediation (Restored) took {stopwatch.Elapsed.TotalSeconds:F1} s.");

			AssertCompleted(state);
			Assert.NotNull(result);
			PortDownInterfaceResultV2 port = Assert.Single(result!.Interfaces);
			Assert.Equal(PortState.OperDown, port.InitialState);
			Assert.Equal(PortDownOutcome.Restored, port.Outcome);
			Assert.Equal(PortState.Up, port.FinalState);
			_ = await ClabLabs.WaitForInterfaceAsync(lab, VyosLab.NODE, interfaceName, ClabLabs.INTERFACE_LOWER_UP, cancellationToken: cancellationToken);
		}
		finally
		{
			await ClabLabs.SetLinkAsync(lab, VyosLab.PEER, interfaceName, up: true, CancellationToken.None);
			await node.RestoreAsync(save: true, $"delete interfaces ethernet {interfaceName}");
		}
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
