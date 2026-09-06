// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The base of the builder family: what every builder that a verb can extend has, the service collection and the credential domain it works for.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="INetTillerBuilder"/> is the root of the family. The scope builders (<see cref="IDriversBuilder"/>, <see cref="IGovernanceBuilder"/>, <see cref="IConfigRulesBuilder"/>, <see cref="IStateBuilder"/>,
/// <see cref="IObservabilityBuilder"/>, <see cref="ICapabilitiesBuilder"/>, <see cref="IDecoratorsBuilder"/> and <see cref="ITemplatesBuilder"/>) are its other members. A package that supplies items to an area writes its
/// verbs as extension methods on the member of the family that stands for the area, so the package never references the package that owns the area, and the verbs are found by completion on the builder; a scope builder may also declare members
/// that its implementer supplies, as <see cref="IDriversBuilder"/> and <see cref="ITemplatesBuilder"/> do.
/// </para>
/// <para>
/// A verb that registers a service adds it to <see cref="Services"/>, keyed by <see cref="Name"/> when the feature belongs to a credential domain, and then records itself with
/// <see cref="FeatureRecording.RecordFeature{TBuilder}"/> so that the feature appears in the <see cref="FeatureCatalog"/>. Implementing the interface is not part of writing a verb; the builders that
/// NetTiller hands out are the ones a verb extends.
/// </para>
/// </remarks>
public interface IFeatureBuilder
{
	/// <summary>Gets the service collection the registration was added to.</summary>
	/// <value>The <see cref="IServiceCollection"/>.</value>
	IServiceCollection Services { get; }

	/// <summary>Gets the service key of the credential domain this builder works for.</summary>
	/// <value>The key, or <see langword="null"/> for the default (unkeyed) registration.</value>
	string? Name { get; }
}
