// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// A plain <see cref="BackgroundService"/> that backs up the configuration of every inventory device flagged
/// <see cref="InventoryDevice.Backup"/> on a fixed interval.
/// </summary>
/// <remarks>
/// It logs only device names, hashes and outcomes, never configuration text, and stores only redacted, normalized text.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the generic host as a hosted service.")]
internal sealed partial class NightlyBackupService(
	DeviceInventory inventory,
	ConfigSnapshotStore store,
	ConfigNormalizer normalizer,
	IOptionsMonitor<SampleOptions> options,
	TimeProvider timeProvider,
	ILogger<NightlyBackupService> logger) : BackgroundService
{
	/// <inheritdoc/>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		BackupOptions backup = options.CurrentValue.Backup;

		if (!backup.Enabled)
		{
			LogDisabled(logger);
			return;
		}

		LogStarting(logger, backup.Interval, backup.InitialDelay);

		try
		{
			await Task.Delay(backup.InitialDelay, timeProvider, stoppingToken).ConfigureAwait(false);

			using PeriodicTimer timer = new(backup.Interval, timeProvider);
			do
			{
				await RunPassAsync(stoppingToken).ConfigureAwait(false);
			}
			while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			// Host shutdown: leave quietly.
		}
	}

	private async Task RunPassAsync(CancellationToken stoppingToken)
	{
		List<InventoryDevice> devices = [.. inventory.All.Where(static device => device.Backup)];
		LogPassStarted(logger, devices.Count);

		int changed = 0;
		int failed = 0;

		foreach (InventoryDevice device in devices)
		{
			switch (await BackUpAsync(device, stoppingToken).ConfigureAwait(false))
			{
				case BackupOutcome.Changed:
					changed++;
					break;
				case BackupOutcome.Failed:
					failed++;
					break;
				case BackupOutcome.Unchanged:
				default:
					break;
			}
		}

		LogPassCompleted(logger, devices.Count, changed, failed);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One device failing for any reason must not stop the loop; the failure is logged by type and the pass continues.")]
	private async Task<BackupOutcome> BackUpAsync(InventoryDevice device, CancellationToken stoppingToken)
	{
		try
		{
			ConfigSnapshot snapshot = await ConfigSnapshotService.CaptureAsync(device, inventory.ClientFor(device), normalizer, ConfigSource.Running, stoppingToken).ConfigureAwait(false);
			bool changed = await store.SaveIfChangedAsync(device.Name, snapshot, stoppingToken).ConfigureAwait(false);

			// Only the device name and a hash prefix are logged. The configuration text never reaches the logger.
			LogBackedUp(logger, device.Name, snapshot.Sha256[..12], changed);
			return changed ? BackupOutcome.Changed : BackupOutcome.Unchanged;
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
		{
			LogFailed(logger, device.Name, exception.GetType().Name);
			return BackupOutcome.Failed;
		}
	}

	[LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Nightly backup is disabled (Sample:Backup:Enabled is false).")]
	private static partial void LogDisabled(ILogger logger);

	[LoggerMessage(EventId = 2, Level = LogLevel.Information, Message = "Nightly backup started: interval {Interval}, first pass after {InitialDelay}.")]
	private static partial void LogStarting(ILogger logger, TimeSpan interval, TimeSpan initialDelay);

	[LoggerMessage(EventId = 3, Level = LogLevel.Information, Message = "Backup pass started for {DeviceCount} device(s).")]
	private static partial void LogPassStarted(ILogger logger, int deviceCount);

	[LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Backup pass completed: {DeviceCount} device(s), {Changed} changed, {Failed} failed.")]
	private static partial void LogPassCompleted(ILogger logger, int deviceCount, int changed, int failed);

	[LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Backed up {Device}: hash {HashPrefix}, changed {Changed}.")]
	private static partial void LogBackedUp(ILogger logger, string device, string hashPrefix, bool changed);

	[LoggerMessage(EventId = 6, Level = LogLevel.Warning, Message = "Backup of {Device} failed: {ErrorKind}.")]
	private static partial void LogFailed(ILogger logger, string device, string errorKind);

	private enum BackupOutcome
	{
		Unchanged,
		Changed,
		Failed,
	}
}
