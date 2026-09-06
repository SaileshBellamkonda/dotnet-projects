// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The scope of the verbs that supply the ordered decorators that wrap the transport of the active protocol.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureDecorators"/> for the callback that registers
/// items, and the callback runs at once. A decorator belongs to the credential domain of the builder that opened the
/// scope, and decorators wrap the transport in the order they were added.
/// </para>
/// <para>
/// The interface declares no members: it is the type that a package extends. A verb is an extension method on <see cref="IDecoratorsBuilder"/> that registers its services in <see cref="IFeatureBuilder.Services"/>, keyed by
/// <see cref="IFeatureBuilder.Name"/> when the feature belongs to a credential domain, records itself with <see cref="FeatureRecording.RecordFeature{TBuilder}"/>, and returns the scope builder it was called on.
/// The default implementation is internal.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "A marker that types the target of the decorator verbs; the verbs are extension methods defined by the packages that supply decorators.")]
public interface IDecoratorsBuilder : IFeatureBuilder
{
}
