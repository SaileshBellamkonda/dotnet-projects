// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A builder of one side, as the client and the server libraries make them.</summary>
internal sealed class RoleBuilder(ISshBuilder builder, SshBuilderRole role) : ISshBuilder
{
	public IServiceCollection Services => builder.Services;

	public string? Name => builder.Name;

	public SshBuilderRole Role => role;
}
