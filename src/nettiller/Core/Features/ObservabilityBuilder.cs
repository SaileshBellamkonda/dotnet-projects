// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The default <see cref="IObservabilityBuilder"/>, created by <see cref="FeatureScopeExtensions.ConfigureObservability"/>.
/// </summary>
/// <param name="services">The service collection of the builder that opened the scope.</param>
/// <param name="name">The service key of the builder that opened the scope, or <see langword="null"/> for the default builder.</param>
internal sealed class ObservabilityBuilder(IServiceCollection services, string? name) : ScopeBuilder(services, name), IObservabilityBuilder
{
}
