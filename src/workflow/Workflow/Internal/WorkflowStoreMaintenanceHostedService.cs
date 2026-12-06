// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Periodically runs a registered store's own maintenance and, when configured, purges old terminal instances.
/// </summary>
/// <remarks>
/// Opt-in — registered only via <see cref="WorkflowServiceCollectionExtensions.AddWorkflowStoreMaintenance"/>,
/// never implicitly by <see cref="WorkflowServiceCollectionExtensions.AddWorkflowWorker"/> or
/// <see cref="WorkflowServiceCollectionExtensions.AddWorkflowClient"/>. A round's two halves fail independently: a
/// failing <see cref="IWorkflowStoreMaintenance.RunMaintenanceAsync"/> call does not stop that same round's
/// purge from running, and either failing does not stop the next scheduled round — see
/// <see cref="RunOneRoundAsync"/>. A maintenance half that answers <see langword="false"/>, because another host is
/// already running one, is skipped rather than failed.
/// </remarks>
/// <param name="store">The store this service maintains and purges against.</param>
/// <param name="options">The tuning to run with, read once at construction — a fresh instance is built per configuration.</param>
/// <param name="timeProvider">The time provider driving <see cref="WorkflowStoreMaintenanceOptions.InitialDelay"/>, the round timer, and the purge cutoff clock.</param>
/// <param name="logger">The logger a failed round is reported to.</param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the DI container via AddWorkflowStoreMaintenance.")]
internal sealed class WorkflowStoreMaintenanceHostedService(
	IWorkflowStore store,
	WorkflowStoreMaintenanceOptions options,
	TimeProvider timeProvider,
	ILogger logger) : BackgroundService
{
	/// <inheritdoc/>
	/// <remarks>
	/// Waits <see cref="WorkflowStoreMaintenanceOptions.InitialDelay"/>, runs one round immediately, then one more
	/// every <see cref="WorkflowStoreMaintenanceOptions.Interval"/> thereafter via <see cref="PeriodicTimer"/> — the
	/// first round is not gated behind waiting for the timer's own first tick as well.
	/// </remarks>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		if (options.InitialDelay > TimeSpan.Zero)
		{
			try
			{
				await Task.Delay(options.InitialDelay, timeProvider, stoppingToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}

		using PeriodicTimer timer = new(options.Interval, timeProvider);
		do
		{
			await RunOneRoundAsync(stoppingToken).ConfigureAwait(false);
		}
		while (await WaitForNextTickAsync(timer, stoppingToken).ConfigureAwait(false));
	}

	/// <summary>Runs the store-maintenance half and the purge half of one round, independently of each other.</summary>
	private async Task RunOneRoundAsync(CancellationToken cancellationToken)
	{
		if (options.RunStoreMaintenance && store is IWorkflowStoreMaintenance maintenance)
		{
			try
			{
				await maintenance.RunMaintenanceAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OperationCanceledException && !exception.IsFatal())
			{
				WorkflowStoreMaintenanceLog.StoreMaintenanceRoundFailed(logger, exception);
			}
		}

		if (options.TerminalRetention is { } retention)
		{
			await PurgeTerminalInstancesAsync(retention, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Purges terminal instances that finished before the retention cutoff, one batch at a time, up to <see cref="WorkflowStoreMaintenanceOptions.MaxPurgeBatchesPerRound"/> batches.</summary>
	/// <remarks>
	/// Stops early once a batch deletes fewer than <see cref="WorkflowStoreMaintenanceOptions.PurgeBatchSize"/>
	/// instances — proof nothing eligible remains, so there is no reason to spend the rest of this round's batch
	/// budget confirming that again.
	/// </remarks>
	private async Task PurgeTerminalInstancesAsync(TimeSpan retention, CancellationToken cancellationToken)
	{
		DateTime cutoff = timeProvider.GetUtcNow().UtcDateTime - retention;
		int deletedThisRound = 0;

		for (int batch = 0; batch < options.MaxPurgeBatchesPerRound; batch++)
		{
			WorkflowPurgeResult result;
			try
			{
				result = await store.PurgeInstancesAsync(new WorkflowPurgeFilter
				{
					CreatedTimeFrom = DateTime.UnixEpoch,
					CreatedTimeTo = cutoff,
					CompletedTimeTo = cutoff,
					RuntimeStatus = options.PurgeStatuses,
					Limit = options.PurgeBatchSize,
				}, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OperationCanceledException && !exception.IsFatal())
			{
				WorkflowStoreMaintenanceLog.PurgeRoundFailed(logger, deletedThisRound, exception);
				return;
			}

			deletedThisRound += result.DeletedInstanceCount;
			if (result.DeletedInstanceCount < options.PurgeBatchSize)
			{
				return;
			}
		}
	}

	/// <summary>Waits for the timer's next tick, translating a stop request into "no more ticks" rather than letting the exception propagate.</summary>
	private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken stoppingToken)
	{
		try
		{
			return await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			return false;
		}
	}
}
