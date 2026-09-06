// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The default <see cref="INetTillerBuilder"/>.
/// </summary>
/// <param name="services">The service collection the registration was added to.</param>
/// <param name="name">The service key, or <see langword="null"/> for the default registration.</param>
internal sealed class NetTillerBuilder(IServiceCollection services, string? name) : INetTillerBuilder
{
	/// <inheritdoc/>
	public IServiceCollection Services { get; } = services;

	/// <inheritdoc/>
	public string? Name { get; } = name;
}
