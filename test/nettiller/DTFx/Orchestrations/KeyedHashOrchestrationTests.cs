// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the backup orchestrations that ask for the keyed hash against fake activities: the request carries the flag only, the worker holds the key, and no key reaches any input, result or history.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyedHashOrchestrationTests
{
	private const string CONFIG = "hostname r1\nntp server 10.0.0.1";

	private static readonly byte[] _key = [.. Enumerable.Range(1, 32).Select(static value => (byte)(value * 7))];

	private static string Plain(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

	/// <summary>
	/// Verifies that a backup that asks for the keyed hash returns the HMAC-SHA256 of the configuration under the key of the worker, not the plain SHA-256, and says that its hashes are keyed.
	/// </summary>
	[Fact]
	public async Task Backup_KeyedHashWithAKeyOnTheWorker_ReturnsKeyedHashes()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.ConfigHashKey = _key;
		harness.Fleet.Device("r1").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);
		ConfigBackupInputV2 input = new(OrchestrationTestData.Target("r1")) { KeyedHash = true };

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal(ConfigHash.ComputeKeyed(CONFIG, _key), run.Result.Sha256);
		Assert.NotEqual(Plain(CONFIG), run.Result.Sha256);
		Assert.True(run.Result.KeyedHash);
		Assert.Equal(run.Result.Sha256, Assert.Single(run.Result.Snapshots).Sha256);
	}

	/// <summary>
	/// Verifies that a backup that does not ask for the keyed hash returns the plain hash even when the worker holds a key, and does not say that its hashes are keyed.
	/// </summary>
	[Fact]
	public async Task Backup_WithoutKeyedHash_ReturnsThePlainHash()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.ConfigHashKey = _key;
		harness.Fleet.Device("r1").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(OrchestrationTestData.Target("r1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(Plain(CONFIG), run.Result.Sha256);
		Assert.False(run.Result.KeyedHash);
	}

	/// <summary>
	/// Verifies that a backup that asks for the keyed hash on a worker without a key fails before any device is touched, with the code <c>Unsupported</c> and a message that names the option.
	/// </summary>
	[Fact]
	public async Task Backup_KeyedHashWithoutAKeyOnTheWorker_FailsBeforeAnyDeviceIo()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		ConfigBackupInputV2 input = new(OrchestrationTestData.Target("r1")) { KeyedHash = true, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Contains("ConfigHashKey", run.Result.Error, StringComparison.Ordinal);
		Assert.False(run.Result.KeyedHash);
		Assert.Null(run.Result.Sha256);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a fleet backup passes the request to every device: each entry carries the keyed hash and says so, and a scheduled backup passes it on to its fleet backup.
	/// </summary>
	[Fact]
	public async Task FleetAndScheduledBackup_KeyedHash_AreKeyedForEveryDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.ConfigHashKey = _key;
		harness.Fleet.Device("r1").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);
		harness.Fleet.Device("r2").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);
		FleetBackupInputV2 fleet = new(OrchestrationTestData.Targets(2)) { KeyedHash = true };
		FleetScheduledBackupInputV2 scheduled = new(OrchestrationTestData.Targets(2)) { KeyedHash = true, Interval = TimeSpan.FromHours(1), MaxIterations = 1 };

		// Act
		HarnessRun<FleetResultV2> fleetRun = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, fleet, TestContext.Current.CancellationToken);
		HarnessRun<FleetResultV2> scheduledRun = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_SCHEDULED_BACKUP_NAME, ORCH_FLEET_SCHEDULED_BACKUP_VERSION, scheduled, TestContext.Current.CancellationToken);

		// Assert
		foreach (FleetDeviceEntryV2 entry in fleetRun.Result.Summary.Devices.Concat(scheduledRun.Result.Summary.Devices))
		{
			Assert.True(entry.KeyedHash);
			Assert.Equal(ConfigHash.ComputeKeyed(CONFIG, _key), entry.AfterSha256);
		}

		Assert.Equal(4, fleetRun.Result.Summary.Devices.Count + scheduledRun.Result.Summary.Devices.Count);
	}

	/// <summary>
	/// Verifies that a fleet backup that asks for the keyed hash on a worker without a key records every device as failed with the code <c>Unsupported</c> and contacts none.
	/// </summary>
	[Fact]
	public async Task FleetBackup_KeyedHashWithoutAKeyOnTheWorker_FailsEveryDeviceBeforeAnyDeviceIo()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetBackupInputV2 input = new(OrchestrationTestData.Targets(2)) { KeyedHash = true, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_BACKUP_NAME, ORCH_FLEET_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, run.Result.Summary.Failed);
		Assert.All(run.Result.Summary.Devices, static entry =>
		{
			Assert.True(entry.Failed);
			Assert.Equal(DeviceErrorCodes.UNSUPPORTED, entry.ErrorCode);
			Assert.False(entry.KeyedHash);
		});
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that the key is in no input, result or history entry of a keyed backup: the orchestration never sees it, so it cannot store it, whichever way it is written down.
	/// </summary>
	[Fact]
	public async Task Backup_KeyedHash_NeverWritesTheKeyAnywhere()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.ConfigHashKey = _key;
		harness.Fleet.Device("r1").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);
		ConfigBackupInputV2 input = new(OrchestrationTestData.Target("r1")) { KeyedHash = true };
		TypelessJsonDataConverter converter = new();

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		string written = string.Concat(converter.Serialize(input), converter.Serialize(run.Result), run.State.Input, run.State.Output, Newtonsoft.Json.JsonConvert.SerializeObject(history));
		Assert.DoesNotContain(Convert.ToBase64String(_key), written, StringComparison.Ordinal);
		Assert.DoesNotContain(Convert.ToHexString(_key), written, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("\"keyedHash\"", converter.Serialize(input), StringComparison.Ordinal);
	}
}
