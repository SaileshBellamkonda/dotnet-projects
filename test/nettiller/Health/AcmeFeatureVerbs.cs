// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Verbs written the way a package outside NetTiller writes them, and the builder they run on: a service collection and a credential domain, with nothing registered, so that the feature log of a test holds what the test records and no
/// default group of NetTiller.
/// </summary>
/// <remarks>
/// <para>
/// The owner is the full name of the assembly that declares the verbs, which is the rule for every package; <see cref="HealthPackageTests"/> compares the constant with the name of the assembly.
/// </para>
/// </remarks>
internal static class AcmeFeatureVerbs
{
	/// <summary>The owner every verb records: the name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Health.Tests";

	/// <summary>The key the root verb of the lease coordinator records.</summary>
	internal const string LEASES_KEY = "acme-leases";

	/// <summary>The key the scope verbs record.</summary>
	internal const string ITEM_KEY = "acme-item";

	/// <summary>Opens a builder over a service collection, without registering anything.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="serviceKey">The credential domain of the builder, or <see langword="null"/> for the default one.</param>
	/// <returns>The builder.</returns>
	internal static INetTillerBuilder AddPlainBuilder(this IServiceCollection services, string? serviceKey = null) => new PlainBuilder(services, serviceKey);

	/// <summary>Reads the feature catalog of a service collection.</summary>
	/// <param name="services">The service collection that a verb recorded in.</param>
	/// <returns>The catalog of a container built from it.</returns>
	internal static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}

	/// <summary>Selects an exclusive container seam from the root builder.</summary>
	/// <param name="builder">The builder.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder UseAcmeLeases(this INetTillerBuilder builder) =>
		builder.RecordFeature(FeatureSeams.LEASE_COORDINATOR, LEASES_KEY, FeatureAction.Selected, FeatureScope.Container, OWNER);

	/// <summary>Selects a session protocol of the credential domain of the builder.</summary>
	/// <param name="builder">The builder.</param>
	/// <param name="protocol">The protocol key.</param>
	/// <returns>The same builder.</returns>
	internal static INetTillerBuilder UseAcmeProtocol(this INetTillerBuilder builder, string protocol) =>
		builder.RecordFeature(FeatureSeams.SESSION_PROTOCOL, protocol, FeatureAction.Selected, FeatureScope.Domain, OWNER);

	/// <summary>Adds a governance item.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IGovernanceBuilder AddAcmeGovernance(this IGovernanceBuilder scope) =>
		scope.RecordFeature(FeatureSeams.GOVERNANCE, ITEM_KEY, FeatureAction.Added, FeatureScope.Container, OWNER);

	/// <summary>Adds a configuration rule.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IConfigRulesBuilder AddAcmeRule(this IConfigRulesBuilder scope) =>
		scope.RecordFeature(FeatureSeams.CONFIG_RULE, ITEM_KEY, FeatureAction.Added, FeatureScope.Container, OWNER);

	private sealed class PlainBuilder(IServiceCollection services, string? name) : INetTillerBuilder
	{
		public IServiceCollection Services { get; } = services;

		public string? Name { get; } = name;
	}
}
