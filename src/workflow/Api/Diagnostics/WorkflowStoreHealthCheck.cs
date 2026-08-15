// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.Workflow.Api.Diagnostics;

/// <summary>
/// Reports whether a task hub's <see cref="IWorkflowStateStore"/> is reachable.
/// </summary>
/// <param name="store">The store facet this instance probes. Resolved per task hub — see <see cref="WorkflowApiHealthCheckExtensions.AddWorkflowStoreHealthCheck"/>.</param>
/// <remarks>
/// <see cref="IWorkflowStateStore.GetWorkflowStateAsync"/> against a deliberately unaddressed instance id is the
/// probe, not <see cref="IWorkflowStateStore.CountAsync"/>: a count scans every instance matching its filter, while
/// a single indexed point lookup — found or not, both are a healthy answer — costs the same as any other read the
/// store serves, so this never becomes the most expensive query a deployment runs merely by being polled often.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via WorkflowApiHealthCheckExtensions.AddWorkflowStoreHealthCheck's HealthCheckRegistration factory.")]
internal sealed class WorkflowStoreHealthCheck(IWorkflowStateStore store) : IHealthCheck
{
	/// <summary>The instance id probed. Not a valid instance id any real workflow could ever be created under — see <see cref="Workflow.WorkflowInstanceId"/>'s own format.</summary>
	private const string PROBE_INSTANCE_ID = "__health-check__";

	/// <inheritdoc/>
	public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		try
		{
			// The result is never inspected — null (not found) and a real snapshot are both proof the store
			// answered. Only an exception means the store itself is unreachable or misbehaving.
			await store.GetWorkflowStateAsync(PROBE_INSTANCE_ID, executionId: null, cancellationToken).ConfigureAwait(false);
			return HealthCheckResult.Healthy();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			return HealthCheckResult.Unhealthy("The workflow store did not respond to a health probe.", exception);
		}
	}
}
