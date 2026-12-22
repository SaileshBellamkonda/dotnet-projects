// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Features;

/// <summary>Registers the features of one client, the default one when <paramref name="name" /> is null.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshClientBuilder(IServiceCollection services, string? name) : ISshClientBuilder
{
	public IServiceCollection Services => services;

	public string? Name => name;
}
