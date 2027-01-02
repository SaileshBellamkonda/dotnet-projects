// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;
using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Asks one store to admit its waiting steps every <see cref="WorkflowLimitConstants.BackstopInterval"/>, which repairs an
/// admission that was missed, and then reads the limit usage to report it.
/// </summary>
/// <remarks>
/// A worker runs one for its own store. A host of the store API registers one with
/// <see cref="WorkflowServiceCollectionExtensions.AddWorkflowLimitBackstop"/>, because remote workers cannot admit steps.
/// Several may run against one store. A store without <see cref="IWorkflowLimitStore"/> has nothing to admit, so nothing
/// runs.
/// <para>
/// Each pass publishes the waiting and admitted steps of every limit name of the hub, summed over its keys, and warns
/// once for each name that the hub does not define. Neither a measurement nor a log message holds a key.
/// </para>
/// </remarks>
/// <param name="store">The store.</param>
/// <param name="timeProvider">The time provider that drives the interval.</param>
/// <param name="logger">The logger a failed pass is reported to.</param>
internal sealed class WorkflowLimitBackstopHostedService(IWorkflowStore store, TimeProvider timeProvider, ILogger logger) : BackgroundService
{
	private readonly HashSet<string> _warnedNames = new(StringComparer.Ordinal);
	private PeriodicTimer? _timer;

	/// <summary>Gets the meter the limit usage is published to.</summary>
	/// <value>The shared engine meter unless the host set one.</value>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <inheritdoc/>
	public override Task StartAsync(CancellationToken cancellationToken)
	{
		if (store is not IWorkflowLimitStore)
		{
			return Task.CompletedTask;
		}

		// Made here and not in ExecuteAsync, which runs later, so that the interval is measured from the start.
		_timer = new PeriodicTimer(WorkflowLimitConstants.BackstopInterval, timeProvider);
		return base.StartAsync(cancellationToken);
	}

	/// <inheritdoc/>
	public override void Dispose()
	{
		_timer?.Dispose();
		base.Dispose();
	}

	/// <inheritdoc/>
	protected override async Task ExecuteAsync(CancellationToken stoppingToken)
	{
		if (_timer is not { } timer || store is not IWorkflowLimitStore limits)
		{
			return;
		}

		EngineMetrics metrics = EngineMetrics.For(Meter);
		try
		{
			while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
			{
				try
				{
					_ = await limits.AdmitWaitingStepsAsync(stoppingToken).ConfigureAwait(false);
				}
				catch (Exception exception) when (!stoppingToken.IsCancellationRequested && !exception.IsFatal())
				{
					WorkflowLimitLog.AdmissionFailed(logger, exception);
				}

				await ReportUsageAsync(limits, metrics, stoppingToken).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			// The host is stopping.
		}
		finally
		{
			metrics.ClearLimitSteps(store.HubName);
		}
	}

	private async Task ReportUsageAsync(IWorkflowLimitStore limits, EngineMetrics metrics, CancellationToken cancellationToken)
	{
		try
		{
			IReadOnlyList<WorkflowLimitUsage> usage = await limits.GetLimitUsageAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
			metrics.UpdateLimitSteps(store.HubName, usage);

			foreach (WorkflowLimitUsage entry in usage)
			{
				if (!entry.IsDefined && _warnedNames.Add(entry.Name))
				{
					WorkflowLimitLog.LimitUndefined(logger, entry.Name, store.HubName);
				}
			}
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested && !exception.IsFatal())
		{
			// An old reading is not reported as the current one.
			metrics.ClearLimitSteps(store.HubName);
			WorkflowLimitLog.UsageReadFailed(logger, exception);
		}
	}
}
