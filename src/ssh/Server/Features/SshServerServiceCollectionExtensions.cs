// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Features;

/// <summary>
/// Starts the set-up of a server in a container.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshServerServiceCollectionExtensions
{
	/// <summary>Adds the services of one server, with the built-in features in force.</summary>
	/// <param name="services">The services of the container.</param>
	/// <param name="name">The name of the server, or <see langword="null"/> for the unnamed one.</param>
	/// <returns>The builder of that server.</returns>
	/// <remarks>
	/// <para>
	/// It does what <c>AddSsh</c> does and registers the server as an <c>IHostedService</c>, so that it starts and
	/// stops with its host, and its <see cref="Hosting.ISshServerConnections"/>, a keyed service when a name is given.
	/// Calling it again with the same name adds nothing. Stopping accepts no further connection, waits for the open ones
	/// until the token of the stop is cancelled and then disconnects them.
	/// </para>
	/// <para>
	/// What measures time, the built-in guards and limits among it, reads the <see cref="TimeProvider"/> of the
	/// container, and the system clock when none is registered. A plug-in that measures time takes it from there too.
	/// </para>
	/// </remarks>
	public static ISshServerBuilder AddSshServer(this IServiceCollection services, string? name = null) => throw new NotImplementedException();
}
