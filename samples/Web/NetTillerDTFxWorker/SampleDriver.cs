// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTillerDTFxWorker;

/// <summary>
/// A hosted service that starts one orchestration through the DTFx client, waits for it, and logs the outcome.
/// </summary>
/// <remarks>
/// <para>
/// Demonstration only: a real system starts orchestrations from its own client or API. The driver runs the scenario named by
/// <c>Sample:Run</c> and then stops the host; with no scenario it does nothing and the process stays a plain worker.
/// </para>
/// <para>
/// It logs outcomes, error codes and hashes, and at most a short single-line excerpt of each command's output. Orchestration
/// results never contain credentials; device output is bounded by <c>NetTillerActivityOptions.MaxOutputLength</c>.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the generic host as a hosted service.")]
internal sealed partial class SampleDriver(
	TaskHubClient client,
	IOptions<SampleOptions> options,
	IHostApplicationLifetime lifetime,
	ILogger<SampleDriver> logger) : BackgroundService
{
	private const int EXCERPT_LENGTH = 48;

	private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(5);

	/// <summary>How long to wait for the Durable Task server to accept a new instance before the scenario gives up.</summary>
	private static readonly TimeSpan _startTimeout = TimeSpan.FromSeconds(30);

	private readonly TypelessJsonDataConverter _converter = new();

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The demonstration reports any failure by type and stops the host; it must not crash the worker with a stack trace full of device text.")]
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		SampleOptions sample = options.Value;
		string run = (sample.Run ?? "none").Trim().ToUpperInvariant();
		if (run == "NONE")
		{
			LogWorkerOnly(logger);
			return;
		}

		try
		{
			SampleInventory inventory = SampleInventory.Load(sample.InventoryPath);
			DeviceTargetV2 device = inventory.Find(sample.Device);

			switch (run)
			{
				case "O2":
					DeviceRunResultV2? runResult = await StartAsync<DeviceRunResultV2>(run, NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, Scenarios.Run(device), sample, stoppingToken).ConfigureAwait(false);
					Print(device.Name, runResult);
					break;
				case "O3":
					FleetResultV2? fleetResult = await StartAsync<FleetResultV2>(run, NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, Scenarios.Fleet(inventory.Devices), sample, stoppingToken).ConfigureAwait(false);
					Print(fleetResult);
					break;
				case "O4":
					ConfigBackupResultV2? backupResult = await StartAsync<ConfigBackupResultV2>(run, NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME, NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_VERSION, Scenarios.Backup(device), sample, stoppingToken).ConfigureAwait(false);
					Print(backupResult);
					break;
				case "O6":
				case "O6-ROLLBACK":
					ConfigPushResultV2? pushResult = await StartAsync<ConfigPushResultV2>(run, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, Scenarios.Push(device, unverifiable: run == "O6-ROLLBACK"), sample, stoppingToken).ConfigureAwait(false);
					Print(pushResult);
					break;
				default:
					LogUnknownScenario(logger, sample.Run ?? run);
					break;
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
		{
			LogScenarioFailed(logger, run, exception.GetType().Name);
		}
		finally
		{
			lifetime.StopApplication();
		}
	}

	private async Task<TResult?> StartAsync<TResult>(string scenario, string name, string version, object input, SampleOptions sample, CancellationToken cancellationToken)
		where TResult : class
	{
		string instanceId = $"nt-{scenario}-{Guid.NewGuid():N}";
		OrchestrationInstance instance;
		try
		{
			// The client call takes no cancellation token and does not give up on its own when the server is down, so the wait is bounded here.
			instance = await client.CreateOrchestrationInstanceAsync(name, version, instanceId, input).WaitAsync(_startTimeout, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			LogStartTimedOut(logger, name, _startTimeout);
			return null;
		}

		LogStarted(logger, name, version, instanceId);

		OrchestrationState? state = await client.WaitForOrchestrationAsync(instance, _timeout, cancellationToken).ConfigureAwait(false);
		if (state is null)
		{
			// A service client may answer a wait that ran out of time with nothing instead of throwing.
			LogTimedOut(logger, instanceId, _timeout);
			return null;
		}

		LogFinished(logger, instanceId, state.OrchestrationStatus, state.Output?.Length ?? 0);
		await ReportHistoryAsync(instance, sample.HistoryDirectory).ConfigureAwait(false);

		if (state.OrchestrationStatus != OrchestrationStatus.Completed || string.IsNullOrEmpty(state.Output))
		{
			// The orchestrations catch device failures and return them in the result; a failed instance means the input was rejected.
			return null;
		}

		return _converter.Deserialize<TResult>(state.Output);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "History is a diagnostic aid; the storage provider may not support it, and that must not fail the scenario.")]
	[SuppressMessage("Performance", "CA1873:Avoid potentially expensive logging", Justification = "Each expensive argument is behind its own logger.IsEnabled guard; the analyzer does not recognize that pattern for source-generated LoggerMessage calls.")]
	private async Task ReportHistoryAsync(OrchestrationInstance instance, string? directory)
	{
		try
		{
			string history = await client.GetOrchestrationHistoryAsync(instance).ConfigureAwait(false);
			Dictionary<string, int> counts = [];
			foreach (JToken historyEvent in JArray.Parse(history))
			{
				string type = (string?)historyEvent["eventType"] ?? "?";
				counts[type] = counts.GetValueOrDefault(type) + 1;
			}

			if (logger.IsEnabled(LogLevel.Information))
			{
				LogHistory(logger, counts.Values.Sum(), history.Length, string.Join(", ", counts.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}")));
			}

			if (!string.IsNullOrWhiteSpace(directory))
			{
				Directory.CreateDirectory(directory);
				await File.WriteAllTextAsync(Path.Combine(directory, $"{instance.InstanceId}.history.json"), history).ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			if (logger.IsEnabled(LogLevel.Information))
			{
				LogHistoryUnavailable(logger, exception.GetType().Name);
			}
		}
	}

	[SuppressMessage("Performance", "CA1873:Avoid potentially expensive logging", Justification = "The body returns early unless logger.IsEnabled(LogLevel.Information); the analyzer does not recognize that guard for source-generated LoggerMessage calls.")]
	private void Print(string device, DeviceRunResultV2? result)
	{
		if (result is null)
		{
			LogRejected(logger);
			return;
		}

		if (!logger.IsEnabled(LogLevel.Information))
		{
			return;
		}

		LogDeviceOutcome(logger, device, result.Outcome.ToString(), result.ErrorCode ?? "-", Excerpt(result.Error));
		foreach (DeviceCommandResultV2 command in result.Commands?.Results ?? [])
		{
			LogCommand(logger, command.Command, command.ErrorCode ?? "ok", command.Output?.Length ?? 0, command.OutputTruncated, Excerpt(command.Output));
		}
	}

	private void Print(FleetResultV2? result)
	{
		if (result is null)
		{
			LogRejected(logger);
			return;
		}

		FleetSummaryV2 summary = result.Summary;
		LogFleet(logger, summary.Total, summary.Succeeded, summary.Failed, summary.NotAttempted, summary.Aborted);
		foreach (FleetDeviceEntryV2 entry in summary.Devices)
		{
			LogDeviceOutcome(logger, entry.Name, entry.Outcome, entry.ErrorCode ?? "-", string.Empty);
		}
	}

	[SuppressMessage("Performance", "CA1873:Avoid potentially expensive logging", Justification = "The body returns early unless logger.IsEnabled(LogLevel.Information); the analyzer does not recognize that guard for source-generated LoggerMessage calls.")]
	private void Print(ConfigBackupResultV2? result)
	{
		if (result is null)
		{
			LogRejected(logger);
			return;
		}

		if (!logger.IsEnabled(LogLevel.Information))
		{
			return;
		}

		LogDeviceOutcome(logger, result.DeviceName, result.Outcome.ToString(), result.ErrorCode ?? "-", Excerpt(result.Error));
		foreach (ConfigBackupSnapshotV2 snapshot in result.Snapshots)
		{
			LogSnapshot(logger, snapshot.Source.ToString(), snapshot.Sha256[..12], snapshot.Length, snapshot.Truncated);
		}
	}

	[SuppressMessage("Performance", "CA1873:Avoid potentially expensive logging", Justification = "The body returns early unless logger.IsEnabled(LogLevel.Information); the analyzer does not recognize that guard for source-generated LoggerMessage calls.")]
	private void Print(ConfigPushResultV2? result)
	{
		if (result is null)
		{
			LogRejected(logger);
			return;
		}

		if (!logger.IsEnabled(LogLevel.Information))
		{
			return;
		}

		LogDeviceOutcome(logger, result.DeviceName, result.Outcome.ToString(), result.ErrorCode ?? "-", Excerpt(result.Error));
		LogPush(logger, result.ChangeApplied, result.Saved, result.RollbackAttempted, result.VerifyAttempts);
	}

	/// <summary>Flattens device text to one short line so a log line never carries a screenful of output.</summary>
	private static string Excerpt(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		string flat = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
		return flat.Length <= EXCERPT_LENGTH ? flat : string.Concat(flat.AsSpan(0, EXCERPT_LENGTH), "...");
	}

	[LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Sample:Run is not set; running as a plain worker. Start an orchestration from any DTFx client, or set Sample:Run=o2|o3|o4|o6|o6-rollback.")]
	private static partial void LogWorkerOnly(ILogger logger);

	[LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Unknown Sample:Run '{Scenario}'. Use o2, o3, o4, o6 or o6-rollback.")]
	private static partial void LogUnknownScenario(ILogger logger, string scenario);

	[LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Scenario {Scenario} failed: {ErrorKind}")]
	private static partial void LogScenarioFailed(ILogger logger, string scenario, string errorKind);

	[LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Started {Orchestration} {Version} as {InstanceId}.")]
	private static partial void LogStarted(ILogger logger, string orchestration, string version, string instanceId);

	[LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "Instance {InstanceId} finished: status {Status}, output {OutputLength} chars.")]
	private static partial void LogFinished(ILogger logger, string instanceId, OrchestrationStatus status, int outputLength);

	[LoggerMessage(EventId = 6, Level = LogLevel.Information, Message = "History: {EventCount} events, {Bytes} chars ({Counts}).")]
	private static partial void LogHistory(ILogger logger, int eventCount, int bytes, string counts);

	[LoggerMessage(EventId = 7, Level = LogLevel.Information, Message = "History is not available from this storage provider ({ErrorKind}).")]
	private static partial void LogHistoryUnavailable(ILogger logger, string errorKind);

	[LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "The orchestration did not complete (the input was rejected or the instance failed); see the worker log.")]
	private static partial void LogRejected(ILogger logger);

	[LoggerMessage(EventId = 9, Level = LogLevel.Information, Message = "Device {Device}: {Outcome}, error code {ErrorCode}. {Error}")]
	private static partial void LogDeviceOutcome(ILogger logger, string device, string outcome, string errorCode, string error);

	[LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "  command '{Command}': {Status}, {OutputLength} chars, truncated {Truncated}: {Excerpt}")]
	private static partial void LogCommand(ILogger logger, string command, string status, int outputLength, bool truncated, string excerpt);

	[LoggerMessage(EventId = 11, Level = LogLevel.Information, Message = "Fleet: {Total} devices, {Succeeded} succeeded, {Failed} failed, {NotAttempted} not attempted, aborted {Aborted}.")]
	private static partial void LogFleet(ILogger logger, int total, int succeeded, int failed, int notAttempted, bool aborted);

	[LoggerMessage(EventId = 12, Level = LogLevel.Information, Message = "  snapshot {Source}: sha256 {HashPrefix}, {Length} chars, truncated {Truncated}.")]
	private static partial void LogSnapshot(ILogger logger, string source, string hashPrefix, int length, bool truncated);

	[LoggerMessage(EventId = 13, Level = LogLevel.Information, Message = "  push: applied {Applied}, saved {Saved}, rollback attempted {RollbackAttempted}, verify attempts {VerifyAttempts}.")]
	private static partial void LogPush(ILogger logger, bool applied, bool saved, bool rollbackAttempted, int verifyAttempts);

	[LoggerMessage(EventId = 14, Level = LogLevel.Warning, Message = "Instance {InstanceId} did not complete within {Timeout}.")]
	private static partial void LogTimedOut(ILogger logger, string instanceId, TimeSpan timeout);

	[LoggerMessage(EventId = 15, Level = LogLevel.Warning, Message = "The Durable Task server did not accept {Orchestration} within {Timeout}; check that it is running and that Sample:BackendUrl points at it.")]
	private static partial void LogStartTimedOut(ILogger logger, string orchestration, TimeSpan timeout);
}
