// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The options type that carries the start-up check of the features: it has no members, and the check is its validation.
/// </summary>
/// <remarks>
/// <para>
/// A host that validates its options on start (<c>ValidateOnStart</c>, which the Generic Host runs before it starts its services) fails to start while a feature has a problem. A type of its own keeps this check apart from
/// <see cref="NetTillerOptions"/>: registering it does not switch on the start-up validation of the other options of NetTiller, which has a cost and a consequence of its own (see
/// <see cref="FeatureRequirementExtensions.RequireFeature"/>). The check is registered together with the first thing that is written to the feature log, because only a write can make a problem.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the options factory when the host validates its options on start.")]
internal sealed class FeatureValidationOptions
{
}
