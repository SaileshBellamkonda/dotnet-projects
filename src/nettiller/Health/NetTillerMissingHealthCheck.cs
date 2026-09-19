// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The check that stands in for a registration whose services were not added, so that the mistake is reported by that check alone.
/// </summary>
/// <remarks>
/// <para>
/// The health check service builds a check outside the part of its run that catches failures, so a registration whose factory throws would take down the report of every check, and with it the probe. A registration of
/// <see cref="NetTillerHealthChecks"/> therefore never throws when its services are missing; it returns this check, which reports the failure status of its registration with a fixed description.
/// </para>
/// </remarks>
internal sealed class NetTillerMissingHealthCheck : IHealthCheck
{
	/// <summary>The description of a check whose services were not added.</summary>
	internal const string DESCRIPTION = "The NetTiller health checks were not added for this credential domain; call AddHealthChecks in the observability scope of its builder.";

	private NetTillerMissingHealthCheck()
	{
	}

	/// <summary>Gets the one instance.</summary>
	/// <value>The check, which keeps no state.</value>
	internal static NetTillerMissingHealthCheck Instance { get; } = new();

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		return Task.FromResult(NetTillerHealthResult.Of(context, HealthStatus.Unhealthy, DESCRIPTION, []));
	}
}
