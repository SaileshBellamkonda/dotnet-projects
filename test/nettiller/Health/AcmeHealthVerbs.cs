// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// A verb written the way a package outside NetTiller writes one that contributes a health check: an extension method on the observability scope that hands its check to
/// <see cref="FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck{T}"/> with the owner constant of the package.
/// </summary>
internal static class AcmeHealthVerbs
{
	/// <summary>The owner the verb records: the name of this assembly, as for the other verbs of the test package.</summary>
	internal const string OWNER = AcmeFeatureVerbs.OWNER;

	/// <summary>The name of the check that <see cref="AddAcmeHealth"/> adds.</summary>
	internal const string CHECK_NAME = "acme";

	/// <summary>The description that <see cref="AcmeHealthCheck"/> reports.</summary>
	internal const string DESCRIPTION = "The Acme check is fine.";

	/// <summary>Adds the check of the Acme package.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IObservabilityBuilder AddAcmeHealth(this IObservabilityBuilder scope) =>
		scope.AddFeatureHealthCheck<AcmeHealthCheck>(OWNER, CHECK_NAME);
}

/// <summary>
/// The health check of the test package. It takes the catalog, so a test proves that the container builds a check that a package contributes, with its dependencies.
/// </summary>
/// <param name="catalog">The catalog of the features.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container.")]
internal sealed class AcmeHealthCheck(FeatureCatalog catalog) : IHealthCheck
{
	/// <summary>The name of the data entry that holds the number of features the check saw.</summary>
	internal const string SEEN = "seen";

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
		Task.FromResult(HealthCheckResult.Healthy(AcmeHealthVerbs.DESCRIPTION, new Dictionary<string, object> { [SEEN] = catalog.Effective.Count }));
}

/// <summary>
/// A second check type of the test package, to prove that a name belongs to the first check added under it.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container.")]
internal sealed class OtherAcmeHealthCheck : IHealthCheck
{
	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
		Task.FromResult(HealthCheckResult.Degraded("The other Acme check."));
}
