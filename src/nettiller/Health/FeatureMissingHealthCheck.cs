// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The check that stands in for a registration of a feature health check whose container does not hold the check, so that the mistake is reported by that check alone.
/// </summary>
/// <remarks>
/// <para>
/// The health check service builds a check outside the part of its run that catches failures, so a registration whose factory throws would take down the report of every check. A registration of
/// <see cref="FeatureHealthChecks"/> therefore never throws when its check is missing (the registrations were made from another service collection than the one the container was built from); it returns this check, which reports
/// the failure status of its registration with a fixed description.
/// </para>
/// </remarks>
internal sealed class FeatureMissingHealthCheck : IHealthCheck
{
	/// <summary>The description of a check that the container does not hold.</summary>
	internal const string DESCRIPTION = "The feature health check was not added to this container; call AddFeatureHealthCheck on the observability builder of its service collection.";

	private FeatureMissingHealthCheck()
	{
	}

	/// <summary>Gets the one instance.</summary>
	/// <value>The check, which keeps no state.</value>
	internal static FeatureMissingHealthCheck Instance { get; } = new();

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return Task.FromResult(NetTillerHealthResult.Of(context, HealthStatus.Unhealthy, DESCRIPTION, []));
	}
}
