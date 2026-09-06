// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The options type that carries the start-up hook of the feature catalog: it has no members, and the hook is its validation.
/// </summary>
/// <remarks>
/// <para>
/// Options that are validated on start are the one hook that runs when a host starts and that Core can use without a reference to the hosting package. A type of its own keeps the hook apart from <see cref="NetTillerOptions"/>:
/// registering the hook does not switch on the validation of the options of NetTiller, which has a cost and a consequence of its own (see <see cref="FeatureRequirementExtensions.RequireFeature"/>).
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the options factory when the host validates its options on start.")]
internal sealed class FeatureStartupOptions
{
}
