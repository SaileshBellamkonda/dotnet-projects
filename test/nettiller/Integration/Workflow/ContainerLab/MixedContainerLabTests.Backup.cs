// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Configuration;
using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <content>The heterogeneous <c>Fleet/Backup</c>, its hash stability, its sensitivity to a change of each vendor, and the redaction of each vendor's secrets.</content>
public sealed partial class MixedContainerLabTests
{
	/// <summary>
	/// A heterogeneous <c>Fleet/Backup</c> (SR Linux, FRR, two Linux hosts, VyOS): every driver reads the running configuration with ITS OWN command (SR Linux <c>info from running /</c>, FRR
	/// <c>show running-config</c>, VyOS <c>show configuration</c>, the Linux hosts <c>cat</c> of their file). The first run has nothing to compare with, so every entry is changed; the next two runs, with the first run's hashes,
	/// find NOTHING changed on any device: the text of every vendor is stable (no volatile line such as a timestamp, uptime or counter reaches the hash). If an entry were unstable the failure names the lines that differ
	/// between two reads. The normalizer of the worker (the one that makes the hashes) treats <c>nokia_srl</c> and <c>frr</c> as <c>ConfigFamily.All</c> (every family's volatile-line patterns) and <c>vyos</c> as no family (only the patterns every
	/// platform shares), so the real texts are also run through it: it must remove no line of SR Linux or VyOS and, from FRR, only the constant <c>Building configuration...</c> banner, a line of the IOS family that
	/// reaches FRR because FRR applies the patterns of every family (over-normalization would hide real changes; under-normalization is the instability the repeat runs rule out).
	/// </summary>
	[Fact]
	public async Task FleetBackup_BackToBackRuns_AreStableForEveryVendorAndTheNormalizerRemovesNothingButTheFrrBanner()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		List<DeviceTargetV2> targets = labFixture.MixedTargets(lab);

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		FleetSummaryV2 first = await FleetBackupAsync(host, targets, [], cancellationToken);
		TimeSpan firstDuration = stopwatch.Elapsed;
		Dictionary<string, string> hashes = first.Devices.ToDictionary(static entry => entry.Name, static entry => entry.AfterSha256!, StringComparer.Ordinal);
		List<FleetSummaryV2> repeats = [];
		for (int run = 0; run < 2; run++)
		{
			repeats.Add(await FleetBackupAsync(host, targets, hashes, cancellationToken));
		}

		Note($"Fleet/Backup of {targets.Count} devices: first run {firstDuration.TotalSeconds:F1} s, three runs {stopwatch.Elapsed.TotalSeconds:F1} s; hashes {string.Join(", ", hashes.Select(static pair => $"{pair.Key}={pair.Value[..8]}"))}.");

		// Assert: the first run
		Assert.All(first.Devices, entry =>
		{
			Assert.True(entry.Changed, $"{entry.Name}: the first run has no previous hash, so the device counts as changed.");
			Assert.Null(entry.BeforeSha256);
			Assert.Matches(_sha256, entry.AfterSha256 ?? string.Empty);
		});
		Assert.Equal(targets.Count, hashes.Values.Distinct(StringComparer.Ordinal).Count());

		// Assert: the repeat runs. An unstable entry is explained with the lines that differ between two reads.
		List<string> unstable = [];
		foreach (FleetSummaryV2 repeat in repeats)
		{
			unstable.AddRange(repeat.Devices.Where(entry => entry.Changed != false || entry.AfterSha256 != hashes[entry.Name]).Select(static entry => entry.Name));
		}

		if (unstable.Count > 0)
		{
			StringBuilder report = new("Fleet/Backup hashes changed between back-to-back runs although nothing was configured:");
			foreach (string name in unstable.Distinct(StringComparer.Ordinal))
			{
				_ = report.AppendLine().Append(CultureInfo.InvariantCulture, $"{name}: {await ExplainInstabilityAsync(host, targets.Single(target => target.Name == name), cancellationToken)}");
			}

			Assert.Fail(report.ToString());
		}

		// Assert: what the normalizer of the worker removes from the real text (ConfigFamily.All for nokia_srl and frr, the shared patterns for vyos).
		IReadOnlyDictionary<string, string> texts = await BackupTextsAsync(host, targets.Where(static target => !MixedLab.Node(target.Name).IsHost), cancellationToken);
		foreach ((string name, string text) in texts)
		{
			string deviceType = MixedLab.Node(name).DeviceType;
			string[] removed = [.. RemovedLines(text, host.Normalizer.Normalize(text, deviceType)).Where(static line => line.Trim().Length > 0)];
			Note($"Normalizer ({deviceType}): {text.Split('\n').Length} lines, removed non-blank lines: {(removed.Length == 0 ? "(none)" : string.Join(" | ", removed))}");
			Assert.Equal(name == MixedLab.FRR ? ["Building configuration..."] : [], removed);
		}
	}

	/// <summary>
	/// The hash follows REAL changes of every vendor: with the baseline hashes of the whole mixed fleet, one change is pushed (<c>Config/Push</c>) to one device at a time, per vendor; then <c>Fleet/Backup</c> marks
	/// ONLY that device changed (every other entry keeps its hash, so a change on SR Linux does not leak into FRR's entry and the other way round, and the normalizer does not swallow a real change), the device itself shows
	/// the change (an oracle read), the change is pushed back out, the device itself shows it gone, and a last <c>Fleet/Backup</c> finds the whole fleet back at its baseline hashes. SR Linux and VyOS commit; FRR and Linux
	/// do not. (VyOS only when its image is available.)
	/// </summary>
	[Fact]
	public async Task FleetBackup_ChangeOnEachVendorInTurn_MarksOnlyThatEntryChangedAndTheRestorationBringsTheBaselineBack()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		List<DeviceTargetV2> targets = labFixture.MixedTargets(lab);
		List<VendorChange> changes = [SrlChange("nt-m1-srl"), FrrChange("nt-m1-frr", "eth2"), LinuxConfigChange("nt-m1-linux", MixedLab.H1)];
		if (labFixture.HasVyos)
		{
			changes.Add(VyosChange("nt-m1-vyos"));
		}

		FleetSummaryV2 baseline = await FleetBackupAsync(host, targets, [], cancellationToken);
		Dictionary<string, string> hashes = baseline.Devices.ToDictionary(static entry => entry.Name, static entry => entry.AfterSha256!, StringComparer.Ordinal);

		try
		{
			foreach (VendorChange change in changes)
			{
				string node = Assert.Single(change.Nodes);
				DeviceTargetV2 target = targets.Single(candidate => candidate.Name == node);
				Stopwatch stopwatch = Stopwatch.StartNew();

				// Act
				Assert.False(await change.IsApplied(lab, node, cancellationToken), $"{change.Vendor}: the change is on {node} before the test applied it.");
				ConfigPushResultV2 applied = await PushAsync(host, target, change.Apply, cancellationToken);
				bool onDevice = await change.IsApplied(lab, node, cancellationToken);
				FleetSummaryV2 changed = await FleetBackupAsync(host, targets, hashes, cancellationToken);
				ConfigPushResultV2 reverted = await PushAsync(host, target, change.Revert, cancellationToken);
				bool stillOnDevice = await change.IsApplied(lab, node, cancellationToken);
				Note($"{change.Vendor}: push, fleet backup and removal took {stopwatch.Elapsed.TotalSeconds:F1} s.");

				// Assert
				Assert.True(applied.Outcome == ConfigPushOutcome.Applied, $"{change.Vendor} apply: {Describe(applied)}");
				Assert.True(onDevice, $"{change.Vendor}: the device does not show the change after a push that reported Applied.");
				Assert.Equal([node], changed.Devices.Where(static entry => entry.Changed == true).Select(static entry => entry.Name));
				FleetDeviceEntryV2 entry = changed.Devices.Single(candidate => candidate.Name == node);
				Assert.Equal(hashes[node], entry.BeforeSha256);
				Assert.NotEqual(hashes[node], entry.AfterSha256);
				Assert.All(changed.Devices.Where(candidate => candidate.Name != node), other => Assert.Equal(hashes[other.Name], other.AfterSha256));
				Assert.True(reverted.Outcome == ConfigPushOutcome.Applied, $"{change.Vendor} revert: {Describe(reverted)}");
				Assert.False(stillOnDevice, $"{change.Vendor}: the device still shows the change after the removal.");
			}

			FleetSummaryV2 restored = await FleetBackupAsync(host, targets, hashes, cancellationToken);
			Assert.All(restored.Devices, entry =>
			{
				Assert.False(entry.Changed, $"{entry.Name} is not back at its baseline hash after every change was removed.");
				Assert.Equal(hashes[entry.Name], entry.AfterSha256);
			});
		}
		finally
		{
			foreach (VendorChange change in changes)
			{
				await ForceRevertAsync(lab, change);
			}
		}
	}

	/// <summary>
	/// Redaction through <c>Config/Backup</c> with <c>IncludeText</c> (<c>Fleet/Backup</c> does not pass that flag through, so a fleet run cannot show text): for each vendor a secret that really is in the device
	/// configuration (SR Linux's own password hash and key blobs; and, staged by the test, an FRR <c>password</c> and <c>enable password</c>, a VyOS SNMP community, trap community and local user password, and a Linux
	/// file with an SNMP community, a hash and a password) is read back with the vendor's own means (the precondition: it is in the device), and is neither in the backup text nor anywhere in the history, input, output
	/// or status of the run. What the device printed is compared with what NetTiller returned, so the test also shows the text is not simply empty. The configuration is put back afterwards, and read back with the
	/// vendor's own means to show that nothing planted is left.
	/// </summary>
	/// <param name="vendor">The vendor under test (<c>srl</c>, <c>frr</c>, <c>linux</c>, <c>vyos</c>).</param>
	[Theory]
	[InlineData(MixedLab.SRL)]
	[InlineData(MixedLab.FRR)]
	[InlineData(MixedLab.H1)]
	[InlineData(MixedLab.VYOS)]
	public async Task ConfigBackup_IncludeText_RedactsTheSecretsOfEachVendor(string vendor)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DeployedContainerLab lab = await labFixture.RequireAsync();
		if (vendor == MixedLab.VYOS)
		{
			labFixture.RequireVyos();
		}

		await using NetTillerWorkerHost host = await labFixture.StartHostAsync(lab, cancellationToken: cancellationToken);
		DeviceTargetV2 target = MixedLab.Target(lab, vendor);
		string[] secrets = [];

		try
		{
			// Act
			secrets = await PlantSecretsAsync(lab, vendor, cancellationToken);
			Assert.NotEmpty(secrets);
			string raw = await ReadRawConfigurationAsync(lab, vendor, cancellationToken);
			(WorkflowInstanceId instance, ConfigBackupResultV2 backup) = await BackupWithTextAsync(host, target, cancellationToken);
			string text = Assert.Single(backup.Snapshots).Text ?? string.Empty;
			IReadOnlyList<(WorkflowSnapshot State, WorkflowHistory History)> tree = await host.GetTreeAsync(instance.InstanceId, TestContext.Current.CancellationToken);

			// Assert: the secrets are really in the device, and in nothing NetTiller kept.
			foreach (string secret in secrets)
			{
				Assert.Contains(secret, raw, StringComparison.Ordinal);
				Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
				foreach ((WorkflowSnapshot node, WorkflowHistory history) in tree)
				{
					Assert.DoesNotContain(secret, history.Json, StringComparison.Ordinal);
					Assert.DoesNotContain(secret, node.Input ?? string.Empty, StringComparison.Ordinal);
					Assert.DoesNotContain(secret, node.Output ?? string.Empty, StringComparison.Ordinal);
					Assert.DoesNotContain(secret, node.CustomStatus ?? string.Empty, StringComparison.Ordinal);
				}
			}

			Assert.DoesNotContain(ClabSecretScan.PRIVATE_KEY_MARKER, text, StringComparison.Ordinal);
			Assert.Contains("<redacted>", text, StringComparison.Ordinal);
			Assert.True(text.Length > 50, $"The backup text of {vendor} is only {text.Length} characters long.");
			Note($"Redaction on {vendor}: {secrets.Length} distinct secrets planted or found, device text {raw.Length} characters, backup text {text.Length}.");
		}
		finally
		{
			await RemoveSecretsAsync(lab, vendor);
		}

		// The restoration, read back with the vendor's own means: nothing the test planted is left (SR Linux's own secrets belong to the image and stay).
		if (vendor != MixedLab.SRL)
		{
			string after = await ReadRawConfigurationAsync(lab, vendor, cancellationToken);
			foreach (string secret in secrets)
			{
				Assert.DoesNotContain(secret, after, StringComparison.Ordinal);
			}

			if (vendor == MixedLab.H1)
			{
				Assert.Equal($"hostname {vendor}\nrevision 1", after.Replace("\r\n", "\n", StringComparison.Ordinal));
			}
		}
	}

	/// <summary>Runs <c>Fleet/Backup</c> and returns its summary (the workflow must have completed and no entry failed).</summary>
	private static async Task<FleetSummaryV2> FleetBackupAsync(NetTillerWorkerHost host, IReadOnlyList<DeviceTargetV2> targets, Dictionary<string, string> previousHashes, CancellationToken cancellationToken)
	{
		FleetBackupInputV2 input = new(targets) { PreviousHashes = previousHashes, Retry = _singleAttempt };
		(WorkflowSnapshot state, FleetResultV2? result) = await host.RunAsync<FleetBackupInputV2, FleetResultV2>(
			NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_NAME, NetTillerWorkflowConstants.WORKFLOW_FLEET_BACKUP_VERSION, input, cancellationToken);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.NotNull(result);
		FleetSummaryV2 summary = result!.Summary;
		Assert.False(summary.Aborted);
		Assert.Equal(targets.Select(static target => target.Name), summary.Devices.Select(static entry => entry.Name));
		foreach (FleetDeviceEntryV2 entry in summary.Devices)
		{
			Assert.True(entry.Outcome == nameof(DeviceOutcome.Succeeded), $"{entry.Name}: backup {entry.Outcome} {entry.ErrorCode}");
		}

		return summary;
	}

	/// <summary>Runs <c>Config/Backup</c> with the text included and returns the instance (to look at its tree) and the result.</summary>
	private static async Task<(WorkflowInstanceId Instance, ConfigBackupResultV2 Result)> BackupWithTextAsync(NetTillerWorkerHost host, DeviceTargetV2 target, CancellationToken cancellationToken)
	{
		WorkflowInstanceId instance = await host.StartWorkflowAsync(
			NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(target) { IncludeText = true, Retry = _singleAttempt });
		(WorkflowSnapshot state, ConfigBackupResultV2? result) = await host.WaitAsync<ConfigBackupResultV2>(instance, cancellationToken: cancellationToken);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.NotNull(result);
		Assert.True(result!.Outcome == DeviceOutcome.Succeeded, $"{target.Name}: {result.ErrorCode}: {result.Error}");
		return (instance, result);
	}

	/// <summary>Reads the text of the given devices through <c>Config/Backup</c> with <c>IncludeText</c>, one run per device, all started together (different devices).</summary>
	private static async Task<IReadOnlyDictionary<string, string>> BackupTextsAsync(NetTillerWorkerHost host, IEnumerable<DeviceTargetV2> targets, CancellationToken cancellationToken)
	{
		Dictionary<string, string> texts = new(StringComparer.Ordinal);
		List<(DeviceTargetV2 Target, WorkflowInstanceId Instance)> started = [];
		foreach (DeviceTargetV2 target in targets)
		{
			started.Add((target, await host.StartWorkflowAsync(
				NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_NAME, NetTillerWorkflowConstants.WORKFLOW_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(target) { IncludeText = true, Retry = _singleAttempt })));
		}

		foreach ((DeviceTargetV2 target, WorkflowInstanceId instance) in started)
		{
			(WorkflowSnapshot _, ConfigBackupResultV2? result) = await host.WaitAsync<ConfigBackupResultV2>(instance, cancellationToken: cancellationToken);
			Assert.True(result is { Outcome: DeviceOutcome.Succeeded }, $"{target.Name}: {result?.ErrorCode}: {result?.Error}");
			texts[target.Name] = Assert.Single(result!.Snapshots).Text ?? string.Empty;
		}

		return texts;
	}

	/// <summary>
	/// Puts the secrets of one vendor into the device (SR Linux already holds its own: nothing is planted) and returns the distinct secret strings the device configuration now contains. The secrets are lower in
	/// risk than real ones but distinctive, so a scan for them cannot hit anything else.
	/// </summary>
	private async Task<string[]> PlantSecretsAsync(DeployedContainerLab lab, string vendor, CancellationToken cancellationToken)
	{
		switch (vendor)
		{
			case MixedLab.SRL:
				// The password hash of the admin user, the AES-encrypted keys and the community blobs of the image's default configuration.
				string raw = await ReadRawConfigurationAsync(lab, vendor, cancellationToken);
				return [.. Regex.Matches(raw, @"\$(?:y|aes1)\$[^\s""]+", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)).Select(static match => match.Value).Distinct(StringComparer.Ordinal)];
			case MixedLab.FRR:
				_ = await MixedAddressing.FrrConfigAsync(lab, vendor, ["password NtFrrVtyPass9", "enable password NtFrrEnable7"], cancellationToken);
				return ["NtFrrVtyPass9", "NtFrrEnable7"];
			case MixedLab.H1:
				_ = await FleetLabs.ShellOrFailAsync(
					lab,
					vendor,
					$"echo 'snmp-server community NtLinuxCommunityB1 RO' >> {MixedLab.LINUX_CONFIG_FILE} && echo 'enable secret 5 $1$abcd$NtLinuxHashC2xyz' >> {MixedLab.LINUX_CONFIG_FILE} && echo 'password NtLinuxPasswordD3' >> {MixedLab.LINUX_CONFIG_FILE}",
					cancellationToken);
				return ["NtLinuxCommunityB1", "$1$abcd$NtLinuxHashC2xyz", "NtLinuxPasswordD3"];
			case MixedLab.VYOS:
				using (MixedVyosClient vyos = MixedVyosClient.Create(lab, labFixture))
				{
					await vyos.CommitAsync(["set service snmp community NtSnmpCommunityA7 authorization ro", "set service snmp trap-target 192.0.2.5 community NtTrapCommunityB8"], cancellationToken);
				}

				return ["NtSnmpCommunityA7", "NtTrapCommunityB8"];
			default:
				throw new ArgumentException($"'{vendor}' is not a vendor of this test.", nameof(vendor));
		}
	}

	/// <summary>Reads the configuration of one device with the vendor's own means (the unredacted text).</summary>
	private static async Task<string> ReadRawConfigurationAsync(DeployedContainerLab lab, string vendor, CancellationToken cancellationToken)
	{
		switch (vendor)
		{
			case MixedLab.SRL:
				return await MixedAddressing.SrlRunAsync(lab, vendor, "info from running /", cancellationToken);
			case MixedLab.FRR:
				return await MixedAddressing.FrrRunAsync(lab, vendor, "show running-config", cancellationToken);
			case MixedLab.H1:
				return await MixedAddressing.LinuxAsync(lab, vendor, $"cat {MixedLab.LINUX_CONFIG_FILE}", cancellationToken);
			case MixedLab.VYOS:
				return await MixedAddressing.VyosOpAsync(lab, vendor, "show configuration commands", cancellationToken);
			default:
				throw new ArgumentException($"'{vendor}' is not a vendor of this test.", nameof(vendor));
		}
	}

	/// <summary>Takes the planted secrets out of the device again (best effort: it runs after a failed test too).</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Restoring the lab runs in a finally block: whatever goes wrong there must not replace the failure of the test.")]
	private async Task RemoveSecretsAsync(DeployedContainerLab lab, string vendor)
	{
		try
		{
			switch (vendor)
			{
				case MixedLab.FRR:
					_ = await MixedAddressing.FrrConfigAsync(lab, vendor, ["no password", "no enable password"], CancellationToken.None);
					break;
				case MixedLab.H1:
					await FleetLabs.SeedConfigAsync(lab, vendor, MixedLab.LINUX_CONFIG_FILE, revision: 1, CancellationToken.None);
					break;
				case MixedLab.VYOS when labFixture.HasVyos:
					using (MixedVyosClient vyos = MixedVyosClient.Create(lab, labFixture))
					{
						await vyos.CommitAsync(["delete service snmp"], CancellationToken.None);
					}

					break;
				default:
					break;
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			Note($"Removing the planted secrets of {vendor} did not work: {ex.GetType().Name}: {ex.Message}");
		}
	}

	/// <summary>The lines of the original text that are not among the lines of the normalized text (a removed line, in either position).</summary>
	private static IEnumerable<string> RemovedLines(string text, string normalized)
	{
		HashSet<string> kept = [.. normalized.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')];
		return text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Where(line => !kept.Contains(line));
	}

	/// <summary>Reads one device twice through <c>Config/Backup</c> with text and says which lines differ between the two reads (the volatile lines).</summary>
	private static async Task<string> ExplainInstabilityAsync(NetTillerWorkerHost host, DeviceTargetV2 target, CancellationToken cancellationToken)
	{
		(_, ConfigBackupResultV2 one) = await BackupWithTextAsync(host, target, cancellationToken);
		(_, ConfigBackupResultV2 two) = await BackupWithTextAsync(host, target, cancellationToken);
		string[] first = (Assert.Single(one.Snapshots).Text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
		string[] second = (Assert.Single(two.Snapshots).Text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
		string[] differing = [.. first.Except(second, StringComparer.Ordinal).Concat(second.Except(first, StringComparer.Ordinal)).Select(static line => line.Length > 160 ? line[..160] : line)];
		return differing.Length == 0 ? $"two immediate reads are identical (hashes {one.Sha256?[..8]} / {two.Sha256?[..8]}); the instability is between the fleet runs" : $"lines that differ between two reads: {string.Join(" | ", differing.Take(10))}";
	}
}
