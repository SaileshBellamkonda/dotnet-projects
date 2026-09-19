// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The verb that lets a package contribute a health check to the observability scope, and the check of the catalog among them.
/// </summary>
/// <remarks>
/// <para>
/// A static class because the verb is an extension method on <see cref="IObservabilityBuilder"/>, opened with <see cref="FeatureScopeExtensions.ConfigureObservability"/>. A package that supplies health checks writes its own
/// verb on the scope and calls this one with the owner constant of the package, so the check appears in the <see cref="FeatureCatalog"/> under the name of the package. The checks of NetTiller itself are added by
/// <see cref="NetTillerHealthChecksBuilderExtensions.AddHealthChecks"/>, which this verb does not change.
/// </para>
/// </remarks>
public static class FeatureHealthCheckBuilderExtensions
{
	/// <summary>The text of the finding that is recorded when another owner already added a check under the name.</summary>
	internal const string NAME_TAKEN = "A health check of this name was added before by another owner; the first one is kept.";

	/// <summary>The text of the finding that is recorded when a check is added from the builder of a credential domain, because the check belongs to the whole container.</summary>
	internal const string APPLIES_TO_EVERY_DOMAIN = "The call applies to every domain.";

	/// <summary>Adds a health check under a name, so that the registrations of <see cref="FeatureHealthChecks.CreateRegistrations"/> include it.</summary>
	/// <typeparam name="T">The health check. The container creates it as a singleton, with the services it asks for; <see cref="FeatureHealthCheck"/> is the check of the catalog.</typeparam>
	/// <param name="builder">The observability scope builder.</param>
	/// <param name="owner">The package that supplies the check: a constant, the full name of its assembly, for example <c>Contoso.NetTiller.Health</c>.</param>
	/// <param name="name">The name of the check, one to 64 letters, digits, dots, hyphens or underscores. The registration is named <see cref="FeatureHealthChecks.NAME_PREFIX"/> followed by it.</param>
	/// <param name="failureStatus">The status that an unhealthy result is reported as, or <see langword="null"/> for <see cref="HealthStatus.Unhealthy"/>.</param>
	/// <param name="tags">The tags of the registration, for example <see cref="NetTillerHealthChecks.READY_TAG"/> to have a readiness probe run the check; <see langword="null"/> for none.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="owner"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="owner"/> or <paramref name="name"/> is not a valid name, or a tag is <see langword="null"/>, empty or whitespace.</exception>
	/// <remarks>
	/// <para>
	/// <b>Opt-in.</b> Health checks are not a default group: nothing is registered until this verb is called. The call registers <typeparamref name="T"/> in the container, keyed by the name, records the check in the
	/// <see cref="FeatureCatalog"/> (the <see cref="FeatureSeams.HEALTH_CHECK"/> seam, container scope, <see cref="FeatureAction.Added"/>) and keeps what the registration needs for <see cref="FeatureHealthChecks.CreateRegistrations"/>.
	/// The host still adds those registrations to its <c>HealthCheckService</c>, because this package takes the abstractions of the health check package only and so has no builder to add them to.
	/// </para>
	/// <para>
	/// <b>Idempotent by owner and name.</b> The same owner adding the same name again registers nothing and records no feature, whichever type and options it passes: the first call stands, so a package may call its verb
	/// from several places. Another owner adding a name that is taken is a clash: nothing is registered or recorded as a feature, so the catalog keeps naming the owner of the check that runs, and a
	/// <see cref="FeatureSeverity.Problem"/> finding is recorded for the second owner. Names are compared ignoring case, like the names of the health check service.
	/// </para>
	/// <para>
	/// <b>Scope.</b> The check belongs to the whole container, not to a credential domain. The credential domain of the builder is recorded with the feature, and a call from the builder of a credential domain (a builder with
	/// a service key) also records a <see cref="FeatureSeverity.Information"/> finding, on every call, because the check applies to every domain; the builder of the default domain records none.
	/// </para>
	/// <para>
	/// The arguments are checked before anything is written, so a call that throws leaves the service collection as it was.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder AddFeatureHealthCheck<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] T>(
		this IObservabilityBuilder builder,
		string owner,
		string name,
		HealthStatus? failureStatus = null,
		IEnumerable<string>? tags = null)
		where T : class, IHealthCheck
	{
		ArgumentNullException.ThrowIfNull(builder);
		FeatureNames.Require(owner, nameof(owner));
		FeatureNames.Require(name, nameof(name));
		string[] registrationTags = [.. tags ?? []];
		foreach (string tag in registrationTags)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(tag, nameof(tags));
		}

		if (builder.Name is not null)
		{
			_ = builder.RecordFinding(FeatureSeams.HEALTH_CHECK, name, FeatureSeverity.Information, APPLIES_TO_EVERY_DOMAIN, owner);
		}

		FeatureHealthCheckKey key = new(name);
		FeatureHealthCheckEntry entry = new(name, owner, provider => provider.GetKeyedService<T>(key), failureStatus, registrationTags);
		switch (FeatureHealthCheckRegistry.For(builder.Services).TryAdd(entry))
		{
			case FeatureHealthCheckOutcome.Added:
				builder.Services.AddKeyedSingleton<T>(key);
				_ = builder.RecordFeature(FeatureSeams.HEALTH_CHECK, name, FeatureAction.Added, FeatureScope.Container, owner);
				break;
			case FeatureHealthCheckOutcome.NameTaken:
				_ = builder.RecordFinding(FeatureSeams.HEALTH_CHECK, name, FeatureSeverity.Problem, NAME_TAKEN, owner);
				break;
			default:
				break;
		}

		return builder;
	}
}
