// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The scope of the verbs that supply the volatile-line, secret-line and redaction rules that normalize and redact configuration text.
/// </summary>
/// <remarks>
/// <para>
/// The scope is opened with <see cref="FeatureScopeExtensions.ConfigureConfigRules"/> for the callback that registers
/// items, and the callback runs at once. The rules belong to the container: every credential domain shares them, and a
/// rule that changes what is normalized changes the hash of a configuration snapshot.
/// </para>
/// <para>
/// The interface declares no members: it is the type that a package extends. A verb is an extension method on <see cref="IConfigRulesBuilder"/> that registers its services in <see cref="IFeatureBuilder.Services"/>, keyed by
/// <see cref="IFeatureBuilder.Name"/> when the feature belongs to a credential domain, records itself with <see cref="FeatureRecording.RecordFeature{TBuilder}"/>, and returns the scope builder it was called on.
/// The default implementation is internal.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "A marker that types the target of the configuration rule verbs; the verbs are extension methods defined by the packages that supply rules.")]
public interface IConfigRulesBuilder : IFeatureBuilder
{
}
