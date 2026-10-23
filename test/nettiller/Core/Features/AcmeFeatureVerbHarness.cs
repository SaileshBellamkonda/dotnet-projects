// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The harness of the reference verbs: four seams, one for each shape a package meets, with the verbs of <see cref="AcmeSeamVerbs"/>.
/// </summary>
/// <remarks>
/// <para>
/// The session protocol is exclusive for each credential domain and offers <c>Use</c> and <c>Update</c>. The lease coordinator is exclusive for the container and offers <c>Use</c>. The policies are a container collection
/// and the transcript sinks a collection for each credential domain; both offer <c>Add</c>, <c>Remove</c> and <c>Update</c> on a scope builder that the delegate opens.
/// </para>
/// <para>
/// The two exclusive seams also supply the probe of what an item owns (<see cref="FeatureVerbSet.Owns"/>), so the scenarios check that a selection drops the registrations of the previous one.
/// </para>
/// </remarks>
internal sealed class AcmeFeatureVerbHarness : IFeatureVerbContractHarness
{
	/// <summary>Gets the verb sets of the reference verbs, which the tests of the suite also break on purpose.</summary>
	/// <value>The four sets.</value>
	internal static IReadOnlyList<FeatureVerbSet> ReferenceSets { get; } =
	[
		new()
		{
			Seam = FeatureSeams.SESSION_PROTOCOL,
			Scope = FeatureScope.Domain,
			Keys = ["acme-ssh", "acme-telnet"],
			Use = static (builder, key) => builder.UseAcmeSessionProtocol(key),
			Update = static (builder, key) => builder.UpdateAcmeSessionProtocol(key),
			Owns = static (services, key, domain) => AcmeSeam.Owns(services, FeatureSeams.SESSION_PROTOCOL, FeatureScope.Domain, key, domain),
		},
		new()
		{
			Seam = FeatureSeams.LEASE_COORDINATOR,
			Scope = FeatureScope.Container,
			Keys = ["acme-leases", "acme-store"],
			Use = static (builder, key) => builder.UseAcmeLeaseCoordinator(key),
			Owns = static (services, key, domain) => AcmeSeam.Owns(services, FeatureSeams.LEASE_COORDINATOR, FeatureScope.Container, key, domain),
		},
		new()
		{
			Seam = FeatureSeams.GOVERNANCE,
			Scope = FeatureScope.Container,
			Keys = ["acme-policy", "acme-approval"],
			Add = static (builder, key) => builder.ConfigureGovernance(scope => scope.AddAcmePolicy(key)),
			Remove = static (builder, key) => builder.ConfigureGovernance(scope => scope.RemoveAcmePolicy(key)),
			Update = static (builder, key) => builder.ConfigureGovernance(scope => scope.UpdateAcmePolicy(key)),
		},
		new()
		{
			Seam = FeatureSeams.TRANSCRIPT_SINK,
			Scope = FeatureScope.Domain,
			Keys = ["acme-file", "acme-memory"],
			Add = static (builder, key) => builder.ConfigureObservability(scope => scope.AddAcmeTranscriptSink(key)),
			Remove = static (builder, key) => builder.ConfigureObservability(scope => scope.RemoveAcmeTranscriptSink(key)),
			Update = static (builder, key) => builder.ConfigureObservability(scope => scope.UpdateAcmeTranscriptSink(key)),
		},
	];

	/// <inheritdoc/>
	public IReadOnlyList<FeatureVerbSet> VerbSets => ReferenceSets;

	/// <inheritdoc/>
	public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

	/// <inheritdoc/>
	public FeatureCatalog ReadCatalog(IServiceCollection services) => AcmeFeatureVerbs.CatalogOf(services);
}
