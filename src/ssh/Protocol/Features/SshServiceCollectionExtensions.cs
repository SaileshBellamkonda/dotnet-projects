// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Starts the set-up of a client or server in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServiceCollectionExtensions
{
	/// <summary>Adds the services of one client or server, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the client or server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that client or server.</returns>
	/// <remarks>
	/// <para>
	/// It registers the <see cref="ISshFeatureCatalog"/> of the container, an <see cref="ISshRegistry"/> of its own for
	/// the name (a keyed service when a name is given), the <see cref="SshLimits"/> options under the name, an
	/// <see cref="ISshRandom"/> unless the host registered one, and the check that stops the host at start while a
	/// problem is open. Calling it again with the same name adds nothing.
	/// </para>
	/// </remarks>
	public static ISshBuilder AddSsh(this IServiceCollection services, string? name = null) => throw new NotImplementedException();
}
