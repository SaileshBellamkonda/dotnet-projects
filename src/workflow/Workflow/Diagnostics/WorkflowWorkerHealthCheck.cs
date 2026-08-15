// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Workflow.Diagnostics;

/// <summary>
/// Reports whether a registered <see cref="WorkflowWorker"/> is currently started.
/// </summary>
/// <param name="worker">The worker this instance probes. Resolved per key — see <see cref="WorkflowHealthCheckExtensions.AddWorkflowWorkerHealthCheck"/>.</param>
/// <remarks>
/// A liveness check, not a readiness one: <see cref="WorkflowWorker.IsRunning"/> answers only whether
/// <c>StartAsync</c> has completed and neither <c>StopAsync</c> nor <c>Dispose</c> has ended that state since — it
/// says nothing about whether the worker's store is itself reachable. A host that also cares about store
/// reachability composes this alongside a separate store-facing check (e.g.
/// <c>WorkflowApiHealthCheckExtensions.AddWorkflowStoreHealthCheck</c> on the API side).
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the DI container via WorkflowHealthCheckExtensions.AddWorkflowWorkerHealthCheck's HealthCheckRegistration factory.")]
internal sealed class WorkflowWorkerHealthCheck(WorkflowWorker worker) : IHealthCheck
{
	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return Task.FromResult(worker.IsRunning
			? HealthCheckResult.Healthy()
			: HealthCheckResult.Unhealthy("The workflow worker is not running."));
	}
}
