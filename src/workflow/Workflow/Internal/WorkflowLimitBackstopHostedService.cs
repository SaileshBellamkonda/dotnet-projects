// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Internal;

/// <summary>
/// Asks one store to admit its waiting steps every <see cref="WorkflowLimitConstants.BackstopInterval"/>, which repairs an
/// admission that was missed.
/// </summary>
/// <remarks>
/// A worker runs one for its own store. A host of the store API registers one with
/// <see cref="WorkflowServiceCollectionExtensions.AddWorkflowLimitBackstop"/>, because remote workers cannot admit steps.
/// Several may run against one store. A store without <see cref="IWorkflowLimitStore"/> has nothing to admit, so nothing
/// runs.
/// </remarks>
/// <param name="store">The store.</param>
/// <param name="timeProvider">The time provider that drives the interval.</param>
/// <param name="logger">The logger a failed pass is reported to.</param>
internal sealed class WorkflowLimitBackstopHostedService(IWorkflowStore store, TimeProvider timeProvider, ILogger logger) : BackgroundService
{
	private PeriodicTimer? _timer;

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
			}
		}
		catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
		{
			// The host is stopping.
		}
	}
}
