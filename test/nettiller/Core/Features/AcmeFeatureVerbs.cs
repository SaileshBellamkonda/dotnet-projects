// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The tests cover the experimental state-source seam.

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Verbs written the way a package outside NetTiller writes them: extension methods on the root builder and on the scope builders that record themselves through
/// <see cref="FeatureRecording.RecordFeature{TBuilder}"/> with a constant owner.
/// </summary>
/// <remarks>
/// <para>
/// The owner is the full name of the assembly that declares the verbs, which is the rule for every package. <see cref="FeatureLogTests"/> compares the constant with the assembly name.
/// </para>
/// </remarks>
internal static class AcmeFeatureVerbs
{
	/// <summary>The owner every verb records: the name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Core.Tests";

	/// <summary>The key the root verbs record.</summary>
	internal const string LEASES_KEY = "acme-leases";

	/// <summary>The key the scope verbs record.</summary>
	internal const string ITEM_KEY = "acme-item";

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

	/// <summary>Adds a device driver.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IDriversBuilder AddAcmeDriver(this IDriversBuilder scope) =>
		scope.RecordFeature(FeatureSeams.DRIVER, ITEM_KEY, FeatureAction.Added, FeatureScope.Container, OWNER);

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

	/// <summary>Adds a state source.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IStateBuilder AddAcmeState(this IStateBuilder scope) =>
		scope.RecordFeature(FeatureSeams.STATE_SOURCE, ITEM_KEY, FeatureAction.Added, FeatureScope.Container, OWNER);

	/// <summary>Adds a transcript sink.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IObservabilityBuilder AddAcmeSink(this IObservabilityBuilder scope) =>
		scope.RecordFeature(FeatureSeams.TRANSCRIPT_SINK, ITEM_KEY, FeatureAction.Added, FeatureScope.Domain, OWNER);

	/// <summary>Adds a management capability.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static ICapabilitiesBuilder AddAcmeCapability(this ICapabilitiesBuilder scope) =>
		scope.RecordFeature(FeatureSeams.MANAGEMENT_CAPABILITY, ITEM_KEY, FeatureAction.Added, FeatureScope.Container, OWNER);

	/// <summary>Adds a transport decorator.</summary>
	/// <param name="scope">The scope builder.</param>
	/// <returns>The same scope builder.</returns>
	internal static IDecoratorsBuilder AddAcmeDecorator(this IDecoratorsBuilder scope) =>
		scope.RecordFeature(FeatureSeams.TRANSPORT_DECORATOR, ITEM_KEY, FeatureAction.Added, FeatureScope.Domain, OWNER);

	/// <summary>Reads the catalog of a service collection the way a host does: from a container built over it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The catalog.</returns>
	internal static FeatureCatalog CatalogOf(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<FeatureCatalog>();
	}
}
