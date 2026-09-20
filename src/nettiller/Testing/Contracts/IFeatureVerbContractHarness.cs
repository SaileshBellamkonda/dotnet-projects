// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What a package supplies to <see cref="FeatureVerbContractScenarios"/>: the verbs it offers on its seams, a way to create a fresh builder for a credential domain, and a way to read the catalog of the features the verbs
/// recorded.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios build a new service collection for each check, create the builders they need over it with <see cref="CreateBuilder"/>, call the verbs of the <see cref="VerbSets"/> and read what the public catalog
/// shows: the features in force, the history and the findings. They assert what the verbs under test recorded, because the library does not compute a finding for a verb: the feature log holds a finding only when the verb
/// records one. They also look at the service collection itself: a repeated <c>Add</c> must leave the number of registrations as it was, and a set that supplies <see cref="FeatureVerbSet.Owns"/> has the registrations of a
/// selection checked as well; the scenarios of <see cref="FeatureVerbContractScenarios.ContainerSeams"/> ask that probe about each registration alone, to tell how many registrations an item has and where they are.
/// </para>
/// <para>
/// A harness lists one <see cref="FeatureVerbSet"/> for each seam the package opens, so one class covers a package whatever mix of exclusive and collection seams it has. A scenario is applied to every set it fits and fails
/// when any of them breaks it; it is reported as not applicable only when no set fits. The harness owns nothing across scenarios, so one instance may be used for all of them. The scenarios of
/// <see cref="FeatureVerbContractScenarios.ContainerSeams"/> and of <see cref="FeatureVerbContractScenarios.PackageSeams"/> are run on the same harness, by name, for the sets that fit them.
/// </para>
/// </remarks>
public interface IFeatureVerbContractHarness
{
	/// <summary>Gets the verbs of the package, one set for each seam.</summary>
	/// <value>At least one set; the list does not change during the life of the harness.</value>
	IReadOnlyList<FeatureVerbSet> VerbSets { get; }

	/// <summary>Creates a fresh builder for a credential domain over a service collection.</summary>
	/// <param name="services">The service collection the scenario owns; every builder of one scenario is created over the same collection.</param>
	/// <param name="domain">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>A builder whose <see cref="IFeatureBuilder.Name"/> is <paramref name="domain"/>, for example the result of the registration of NetTiller for that key.</returns>
	INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain);

	/// <summary>Reads the catalog of the features that the verbs recorded in a service collection.</summary>
	/// <param name="services">The service collection the builders were created over.</param>
	/// <returns>The catalog, as a host gets it from a container built over <paramref name="services"/>.</returns>
	FeatureCatalog ReadCatalog(IServiceCollection services);
}
