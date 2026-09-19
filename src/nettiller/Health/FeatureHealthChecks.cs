// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The registrations of the health checks that packages contributed with <see cref="FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck{T}"/>, for the host to add to its <c>HealthCheckService</c>.
/// </summary>
/// <remarks>
/// <para>
/// This package takes the abstractions of the health check package only, which hold the types a check is written against but not the <c>HealthCheckService</c> or its builder, so it cannot add a check to a host's service
/// (Core takes no health check package at all). The host adds the registrations that <see cref="CreateRegistrations"/> returns, once, after it has configured NetTiller:
/// </para>
/// <code>
/// services.AddNetTiller("NetTiller")
///     .ConfigureObservability(scope => scope.AddFeatureHealthCheck&lt;FeatureHealthCheck&gt;("Contoso.Host", "catalog"));
/// IHealthChecksBuilder checks = services.AddHealthChecks();
/// foreach (HealthCheckRegistration registration in FeatureHealthChecks.CreateRegistrations(services))
/// {
///     checks.Add(registration);
/// }
/// </code>
/// <para>
/// Nothing is registered unless a package or the host added a check: a service collection to which no feature health check was added has no registration, so a report holds the feature checks that were added and no others.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class FeatureHealthChecks
{
	/// <summary>The start of the name of every registration; the name the check was added under follows it. The prefix keeps the name of a contributed check apart from the names in <see cref="NetTillerHealthChecks"/>.</summary>
	public const string NAME_PREFIX = "nettiller-feature-";

	/// <summary>Creates the registrations of the feature health checks that were added to a service collection.</summary>
	/// <param name="services">The service collection the checks were added to, through the observability builder.</param>
	/// <returns>One registration for each check, in the order the checks were added, named <see cref="NAME_PREFIX"/> followed by the name of the check; empty when no check was added.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The registrations are made from the checks that were added when this method is called, so call it after the verbs: a check added later has no registration. The registrations resolve their check from the container
	/// when they run. A container that does not hold the check, because it was built from another service collection, does not make the registration throw (the health check service would fail the whole report); the entry
	/// reports the failure status of its registration with a fixed description that says what to add.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<HealthCheckRegistration> CreateRegistrations(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		FeatureHealthCheckRegistry? registry = FeatureHealthCheckRegistry.Find(services);
		if (registry is null)
		{
			return [];
		}

		return [.. registry.Entries.Select(static entry => new HealthCheckRegistration(
			NAME_PREFIX + entry.Name,
			provider => entry.Resolve(provider) ?? FeatureMissingHealthCheck.Instance,
			entry.FailureStatus,
			entry.Tags))];
	}
}
