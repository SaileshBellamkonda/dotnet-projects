// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// O4, <c>NetTiller/Config/Backup</c>, and O5, <c>NetTiller/Fleet/Backup</c>: the configuration hash of a device that prints volatile lines, the changed flag, and what the
/// history and the logs keep of a configuration that holds secrets.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigBackupOrchestrationTests(DtfxFixture fixture) : IClassFixture<DtfxFixture>
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	/// <summary>The secrets the simulated IOS configuration holds, none of which may appear anywhere but on the device.</summary>
	private static readonly string[] _configSecrets = ["hunter2pass", "$1$vK3d$Qm4zTb8LcWn2PdYe6RjXa1", "S3cretComm"];

	private DtfxHost Host => fixture.Host;

	#region Backup

	/// <summary>
	/// Verifies that the hash is stable across runs: the device prints a different change time and size on every read, and the hash of the normalized text is the same, so
	/// a run given the previous hash reports no change. The hash is 64 upper-case hexadecimal characters.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Backup_OfAConfigurationThatDiffersOnlyInVolatileLines_ReturnsTheSameHashAndNoChange()
	{
		// Arrange
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(new ConfigStore()), cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 target = DtfxOperations.Target(device, "cisco_ios");

		// Act
		ConfigBackupResultV2 first = (await Host.RunBackupAsync(new ConfigBackupInputV2(target) { Retry = DtfxOperations.Retry(1) }, TestContext.Current.CancellationToken)).Completed;
		ConfigBackupResultV2 second = (await Host.RunBackupAsync(new ConfigBackupInputV2(target) { PreviousSha256 = first.Sha256, Retry = DtfxOperations.Retry(1) }, TestContext.Current.CancellationToken)).Completed;

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, first.Outcome);
		Assert.Matches("^[0-9A-F]{64}$", first.Sha256);
		Assert.True(first.Changed, "Without a previous hash the first backup counts as a change.");
		Assert.Equal(first.Sha256, second.Sha256);
		Assert.False(second.Changed);
		Assert.Equal(first.Sha256, second.PreviousSha256);
	}

	/// <summary>
	/// Verifies that a real change of the device changes the hash and sets the changed flag.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Backup_AfterTheDeviceConfigurationChanged_ReturnsANewHashAndTheChangedFlag()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(store), cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 target = DtfxOperations.Target(device, "cisco_ios");
		ConfigBackupResultV2 before = (await Host.RunBackupAsync(new ConfigBackupInputV2(target) { Retry = DtfxOperations.Retry(1) }, TestContext.Current.CancellationToken)).Completed;

		// Act
		store.Apply("interface Loopback99");
		ConfigBackupResultV2 after = (await Host.RunBackupAsync(new ConfigBackupInputV2(target) { PreviousSha256 = before.Sha256, Retry = DtfxOperations.Retry(1) }, TestContext.Current.CancellationToken)).Completed;

		// Assert
		Assert.NotEqual(before.Sha256, after.Sha256);
		Assert.True(after.Changed);
		Assert.Equal(before.Sha256, after.PreviousSha256);
	}

	/// <summary>
	/// Verifies that the snapshot text is redacted (the password, the enable secret and the SNMP community are masked), and that nothing of the unredacted configuration
	/// is anywhere in the history of the run or in the logs of the worker: the activity redacts before the text is returned, so the raw text never reaches Durable Task.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Backup_WithIncludeText_ReturnsARedactedSnapshotAndTheHistoryHoldsNoUnredactedText()
	{
		// Arrange
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(new ConfigStore()), cancellationToken: TestContext.Current.CancellationToken);
		ConfigBackupInputV2 input = new(DtfxOperations.Target(device, "cisco_ios")) { IncludeText = true, Retry = DtfxOperations.Retry(1) };

		// Act
		DtfxRun<ConfigBackupResultV2> run = await Host.RunBackupAsync(input, TestContext.Current.CancellationToken);

		// Assert
		ConfigBackupResultV2 backup = run.Completed;
		run.Expect(backup.Snapshots.Count == 1, $"The backup of one device returns one snapshot; it returned {backup.Snapshots.Count} (outcome {backup.Outcome}, {backup.ErrorCode}: {backup.Error}).");
		ConfigBackupSnapshotV2 snapshot = Assert.Single(backup.Snapshots);
		Assert.NotNull(snapshot.Text);
		Assert.Contains(ConfigRedactor.MASK, snapshot.Text, StringComparison.Ordinal);
		Assert.Contains("hostname router", snapshot.Text, StringComparison.Ordinal);
		SecretScan.AssertClean("the snapshot text", snapshot.Text, _configSecrets);
		SecretScan.AssertClean("the history", run.HistoryJson, _configSecrets);
		SecretScan.AssertClean("the orchestration output", run.State.Output, _configSecrets);
		SecretScan.AssertClean("the worker log", Host.Logs.Text(), _configSecrets);
	}

	/// <summary>
	/// Verifies that without <c>IncludeText</c> the orchestration result carries the hash and the length but no text, and that even then the history of the activity holds only
	/// the redacted text.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Backup_WithoutIncludeText_ReturnsTheHashAndNoTextAndTheHistoryStaysRedacted()
	{
		// Arrange
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(new ConfigStore()), cancellationToken: TestContext.Current.CancellationToken);
		ConfigBackupInputV2 input = new(DtfxOperations.Target(device, "cisco_ios")) { Retry = DtfxOperations.Retry(1) };

		// Act
		DtfxRun<ConfigBackupResultV2> run = await Host.RunBackupAsync(input, TestContext.Current.CancellationToken);

		// Assert
		ConfigBackupSnapshotV2 snapshot = Assert.Single(run.Completed.Snapshots);
		Assert.Null(snapshot.Text);
		Assert.True(snapshot.Length > 0);
		Assert.False(snapshot.Truncated);
		SecretScan.AssertClean("the history", run.HistoryJson, _configSecrets);
	}

	/// <summary>
	/// Verifies, on the read-only path that retries, that a source the platform does not have (the startup configuration of IOS XR) fails as <c>Unsupported</c> and is not
	/// retried although the policy allows three attempts: the history has exactly one read.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Backup_OfAStartupConfigurationTheDriverDoesNotHave_FailsUnsupportedWithoutRetry()
	{
		// Arrange
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("cisco_xr", new ConfigStore()), cancellationToken: TestContext.Current.CancellationToken);
		ConfigBackupInputV2 input = new(DtfxOperations.Target(device, "cisco_xr")) { Sources = [DeviceConfigSource.Startup], Retry = DtfxOperations.Retry(3) };

		// Act
		DtfxRun<ConfigBackupResultV2> run = await Host.RunBackupAsync(input, TestContext.Current.CancellationToken);

		// Assert
		ConfigBackupResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.GET_CONFIG));
	}

	#endregion

	#region Fleet backup

	/// <summary>
	/// Verifies the fleet backup: one child orchestration per device, the previous hashes are matched by device name, and the entries carry the before and after hashes and the
	/// changed flag, including for a device that cannot be reached.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetBackup_WithPreviousHashes_ReportsWhichDevicesChanged()
	{
		// Arrange
		ConfigStore unchangedStore = new();
		ConfigStore changedStore = new();
		await using ScriptedSshServer unchanged = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(unchangedStore), cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer changed = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(changedStore), cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 unchangedTarget = DtfxOperations.Target(unchanged, "cisco_ios", "unchanged");
		DeviceTargetV2 changedTarget = DtfxOperations.Target(changed, "cisco_ios", "changed");
		DeviceTargetV2 downTarget = DtfxOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "down");
		CancellationToken testToken = TestContext.Current.CancellationToken;

		string unchangedBefore = (await Host.RunBackupAsync(new ConfigBackupInputV2(unchangedTarget) { Retry = DtfxOperations.Retry(1) }, testToken)).Completed.Sha256!;
		string changedBefore = (await Host.RunBackupAsync(new ConfigBackupInputV2(changedTarget) { Retry = DtfxOperations.Retry(1) }, testToken)).Completed.Sha256!;
		changedStore.Apply("interface Loopback7");
		FleetBackupInputV2 input = new([unchangedTarget, changedTarget, downTarget])
		{
			PreviousHashes = new Dictionary<string, string> { ["unchanged"] = unchangedBefore, ["changed"] = changedBefore },
			Retry = DtfxOperations.Retry(1),
		};

		// Act
		DtfxRun<FleetResultV2> run = await Host.RunFleetBackupAsync(input, testToken);

		// Assert
		FleetSummaryV2 summary = run.Completed.Summary;
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		FleetDeviceEntryV2 unchangedEntry = Assert.Single(summary.Devices, device => device.Name == "unchanged");
		FleetDeviceEntryV2 changedEntry = Assert.Single(summary.Devices, device => device.Name == "changed");
		FleetDeviceEntryV2 downEntry = Assert.Single(summary.Devices, device => device.Name == "down");
		run.Expect(unchangedEntry.Changed == false && unchangedBefore == unchangedEntry.AfterSha256, $"A device whose configuration did not change is reported unchanged; Changed={unchangedEntry.Changed}, before {unchangedBefore}, after {unchangedEntry.AfterSha256}, outcome {unchangedEntry.Outcome} {unchangedEntry.ErrorCode}.");
		Assert.True(changedEntry.Changed);
		Assert.Equal(changedBefore, changedEntry.BeforeSha256);
		Assert.NotEqual(changedBefore, changedEntry.AfterSha256);
		Assert.True(downEntry.Failed);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, downEntry.ErrorCode);
	}

	#endregion
}
