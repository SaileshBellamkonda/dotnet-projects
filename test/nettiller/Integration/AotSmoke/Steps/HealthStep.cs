// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The health checks, run without a health check service or a host: the registrations NetTiller returns are built through their factories and the checks are asked directly, the way
/// a host's health check service would.
/// </summary>
internal static class HealthStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static async Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("health");
		IReadOnlyList<HealthCheckRegistration> registrations = NetTillerHealthChecks.CreateRegistrations([null, SmokeHost.LAB_KEY]);
		SmokeOutput.Fact("registrations", SmokeOutput.Number(registrations.Count));

		int unhealthy = 0;
		foreach (HealthCheckRegistration registration in registrations)
		{
			IHealthCheck check = registration.Factory(host.Provider);
			HealthCheckResult result = await check.CheckHealthAsync(new HealthCheckContext { Registration = registration }, cancellationToken);
			SmokeOutput.Fact(registration.Name + " [" + string.Join(',', registration.Tags.Order(StringComparer.Ordinal)) + "]", result.Status.ToString());
			if (result.Status != HealthStatus.Healthy)
			{
				unhealthy++;
			}
		}

		SmokeOutput.Check("every check is healthy after the traffic of the steps", unhealthy == 0);

		NetTillerTelemetry telemetry = host.Provider.GetRequiredService<NetTillerTelemetry>();
		NetTillerHealthSnapshot snapshot = telemetry.Health.GetSnapshot();
		SmokeOutput.Check("the snapshot counts the traffic of the steps", snapshot.ConnectAttempts > 0 && snapshot.CommandRuns > 0 && snapshot.LastSuccessAt is not null);
		SmokeOutput.Check("the snapshot knows the default domain", snapshot.LastSuccessByDomain.ContainsKey("default"));
	}
}
