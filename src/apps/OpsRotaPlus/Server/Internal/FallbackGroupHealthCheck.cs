// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Store;
using GoldBull.OpsRotaPlus.Workflow;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Reports the host unhealthy while a group that failed deliveries depend on does not exist or is inactive.</summary>
/// <remarks>
/// A delivery that cannot be applied opens an alert in the assignment group for failures, which falls back to the fallback
/// group. With an id that names no group nobody is paged, and the sender, which already has its answer, does not try again.
/// </remarks>
internal sealed class FallbackGroupHealthCheck(
	IOpsRotaPlusDataOperations data,
	IOptions<OpsRotaPlusStepsOptions> steps,
	IOptions<OpsRotaPlusIntakeOptions> intake) : IHealthCheck
{
	public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		if (steps.Value.FallbackGroupId is { } fallback
			&& await data.GetGroupByIdAsync(fallback, cancellationToken).ConfigureAwait(false) is not { IsActive: true })
		{
			return HealthCheckResult.Unhealthy("The configured fallback group does not exist or is inactive.");
		}

		return intake.Value.FailureAssignmentGroupId is { } failures
			&& await data.GetAssignmentGroupByIdAsync(failures, cancellationToken).ConfigureAwait(false) is not { IsActive: true }
			? HealthCheckResult.Unhealthy("The assignment group for failed deliveries does not exist or is inactive.")
			: HealthCheckResult.Healthy();
	}
}
