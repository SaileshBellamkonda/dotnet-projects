// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Extension methods on the observability scope that add the NetTiller health checks to a registration returned by <c>AddNetTiller</c>, and take them away again.
/// </summary>
/// <remarks>
/// <para>
/// The checks judge the snapshot that <see cref="NetTillerHealth.GetSnapshot(TimeSpan)"/> takes from the counters of the telemetry of the process: the counters of the session pool, the device slots, the session closes and
/// the credential domains that the client feeds as it works. They need no host and no ASP.NET Core. See <see cref="NetTillerHealthChecks"/> for the names, the tags and how to add the registrations to a <c>HealthCheckService</c>.
/// </para>
/// <para>
/// <b>Scope: the credential domain.</b> The verbs are extension methods on <see cref="IObservabilityBuilder"/>, the scope that <see cref="FeatureScopeExtensions.ConfigureObservability"/> opens, and record themselves in the
/// feature log (<see cref="FeatureCatalog"/>) on the health-check seam, for the credential domain of the builder (the default builder is the default domain), under the owner of this package (the full name of its assembly),
/// with the key <c>nettiller</c>. The checks of the process are shared by the domains: they stay while at least one domain holds the checks.
/// </para>
/// </remarks>
public static class NetTillerHealthChecksBuilderExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Health";

	/// <summary>The key under which the NetTiller health checks of a credential domain are recorded in the feature log.</summary>
	internal const string CHECKS_KEY = "nettiller";

	/// <summary>Adds the NetTiller health checks for this credential domain and for the process.</summary>
	/// <param name="builder">The observability scope builder.</param>
	/// <param name="configure">Optional options callback. It runs each time the registration is added, in order; it configures the options named by the service key of the builder (the options without a name for the default registration).</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// Calling it again, for the same or another credential domain, adds no second copy of a check: the checks of the process are added once, and a keyed registration adds the check of its own domain. The checks of the
	/// process (<see cref="NetTillerHealthChecks.ENGINE_NAME"/>, <see cref="NetTillerHealthChecks.POOL_NAME"/>, <see cref="NetTillerHealthChecks.LEASES_NAME"/> and <see cref="NetTillerHealthChecks.CLOSES_NAME"/>) read the options
	/// without a name, so configure them on the default registration or with <c>services.Configure&lt;NetTillerHealthOptions&gt;</c>; the check of a domain reads the options of its service key.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder AddHealthChecks(this IObservabilityBuilder builder, Action<NetTillerHealthOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = FeatureOperations.Add(builder, OWNER, FeatureSeams.HEALTH_CHECK, CHECKS_KEY, FeatureScope.Domain);

		IServiceCollection services = builder.Services;
		string optionsName = builder.Name ?? Options.DefaultName;
		OptionsBuilder<NetTillerHealthOptions> optionsBuilder = services.AddOptions<NetTillerHealthOptions>(optionsName);
		if (configure is not null)
		{
			_ = optionsBuilder.Configure(configure);
		}

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerHealthOptions>, NetTillerHealthOptionsValidator>());
		services.TryAddSingleton<IHealthSource>(static provider => new TelemetryHealthSource(provider.GetRequiredService<NetTillerHealth>()));
		services.TryAddSingleton(static provider => new NetTillerEngineHealthCheck(provider.GetRequiredService<IHealthSource>(), provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>()));
		services.TryAddSingleton(static provider => new NetTillerPoolHealthCheck(provider.GetRequiredService<IHealthSource>(), provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>()));
		services.TryAddSingleton(static provider => new NetTillerLeaseHealthCheck(provider.GetRequiredService<IHealthSource>(), provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>()));
		services.TryAddSingleton(static provider => new NetTillerCloseHealthCheck(provider.GetRequiredService<IHealthSource>(), provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>()));

		string? domain = builder.Name;
		services.TryAddKeyedSingleton(NetTillerHealth.BoundDomain(domain), (provider, _) =>
			new NetTillerDomainHealthCheck(provider.GetRequiredService<IHealthSource>(), provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>(), optionsName, domain));
		return builder;
	}

	/// <summary>Removes the NetTiller health checks of this credential domain, and the checks of the process when no other domain holds them.</summary>
	/// <param name="builder">The observability scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The check of the credential domain of the builder goes at once (the check of the default domain for the default builder). The checks of the process (<see cref="NetTillerHealthChecks.ENGINE_NAME"/>,
	/// <see cref="NetTillerHealthChecks.POOL_NAME"/>, <see cref="NetTillerHealthChecks.LEASES_NAME"/> and <see cref="NetTillerHealthChecks.CLOSES_NAME"/>) are shared by the domains, so they go only when no other domain
	/// holds the NetTiller health checks in the feature log. The services are found by their type, so a registration of one of them that the host made itself goes with them. The options callbacks stay registered: they take effect only while a check reads them.
	/// A registration that <see cref="NetTillerHealthChecks.CreateRegistrations"/> returned stays valid; its check then reports the failure status with the fixed description that says what to add. Removing checks that are not
	/// there is information, not a problem.
	/// </para>
	/// </remarks>
	public static IObservabilityBuilder RemoveHealthChecks(this IObservabilityBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		IServiceCollection services = builder.Services;
		string bound = NetTillerHealth.BoundDomain(builder.Name);
		List<FeatureRecord> others = [.. FeatureRecording.Effective(builder).Where(record => string.Equals(record.Seam, FeatureSeams.HEALTH_CHECK, StringComparison.OrdinalIgnoreCase)
			&& string.Equals(record.Key, CHECKS_KEY, StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(record.Domain, builder.Name, StringComparison.Ordinal))];

		if (!others.Exists(record => string.Equals(NetTillerHealth.BoundDomain(record.Domain), bound, StringComparison.Ordinal)))
		{
			_ = services.RemoveAllKeyed<NetTillerDomainHealthCheck>(bound);
		}

		if (others.Count == 0)
		{
			_ = services.RemoveAll<NetTillerEngineHealthCheck>();
			_ = services.RemoveAll<NetTillerPoolHealthCheck>();
			_ = services.RemoveAll<NetTillerLeaseHealthCheck>();
			_ = services.RemoveAll<NetTillerCloseHealthCheck>();
			_ = services.RemoveAll<IHealthSource>();
		}

		_ = FeatureOperations.Remove(builder, OWNER, FeatureSeams.HEALTH_CHECK, CHECKS_KEY, FeatureScope.Domain);
		return builder;
	}
}
