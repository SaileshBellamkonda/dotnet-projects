// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The base of the scope builders that NetTiller hands to the callback of an opener: the service collection and the service key of the builder that opened the scope.
/// </summary>
/// <param name="services">The service collection of the builder that opened the scope.</param>
/// <param name="name">The service key of the builder that opened the scope, or <see langword="null"/> for the default builder.</param>
internal abstract class ScopeBuilder(IServiceCollection services, string? name) : IFeatureBuilder
{
	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public string? Name { get; } = name;
}
