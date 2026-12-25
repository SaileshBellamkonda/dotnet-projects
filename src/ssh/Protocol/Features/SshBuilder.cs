// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The builder of one client or server, and each of its scopes.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshBuilder(IServiceCollection services, string? name, SshBuilderRole role = SshBuilderRole.Shared)
	: ISshBuilder, ISshAlgorithmsBuilder, ISshAuthenticationBuilder, ISshChannelsBuilder, ISshForwardingBuilder, ISshGovernanceBuilder,
		ISshObservabilityBuilder, ISshTransportBuilder
{
	/// <inheritdoc />
	public IServiceCollection Services => services;

	/// <inheritdoc />
	public string? Name => name;

	/// <inheritdoc />
	public SshBuilderRole Role => role;
}
