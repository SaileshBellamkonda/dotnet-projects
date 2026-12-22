// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Features;

/// <summary>
/// Starts the set-up of a client in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshClientServiceCollectionExtensions
{
	/// <summary>Adds the services of one client, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the client, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that client.</returns>
	/// <remarks>
	/// <para>
	/// It does what <c>AddSsh</c> does and registers the client, its
	/// connection pool and its session client under the name. Calling it again with the same name adds nothing.
	/// </para>
	/// <para>
	/// What measures time, the pool and its policies among it, reads the <see cref="TimeProvider"/> of the container,
	/// and the system clock when none is registered. A plug-in that measures time takes it from there too.
	/// </para>
	/// <para>
	/// The client logs through the <c>ILoggerFactory</c> of the container, and nothing when none is registered.
	/// </para>
	/// </remarks>
	public static ISshClientBuilder AddSshClient(this IServiceCollection services, string? name = null) => throw new NotImplementedException();
}
