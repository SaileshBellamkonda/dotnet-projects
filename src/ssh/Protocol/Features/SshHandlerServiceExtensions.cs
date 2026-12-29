// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Reads the handlers, subsystems, forwarding items and extensions that serve one side of a connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshHandlerServiceExtensions
{
	/// <summary>Gets the handlers, subsystems, forwarding items or extensions of one client or server.</summary>
	/// <typeparam name="T">
	/// <see cref="ISshChannelHandler"/>, <see cref="ISshChannelRequestHandler"/>, <see cref="ISshGlobalRequestHandler"/>,
	/// <see cref="ISshSubsystem"/>, <see cref="ISshForwardingProtocol"/>, <see cref="ISshForwardingConnector"/>,
	/// <see cref="ISshForwardingListenerFactory"/>, <see cref="ISshForwardingPolicy"/> or <see cref="ISshExtension"/>.
	/// </typeparam>
	/// <param name="provider">The container.</param>
	/// <param name="name">The name of the client or server, or <see langword="null"/> for the unnamed one.</param>
	/// <param name="role">The side that reads.</param>
	/// <returns>
	/// Those registered for both sides under the name, then those registered for <paramref name="role"/> only.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	public static IEnumerable<T> GetSshHandlers<T>(this IServiceProvider provider, string? name, SshBuilderRole role)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(provider);
		IEnumerable<T> shared = name is null ? provider.GetServices<T>() : provider.GetKeyedServices<T>(name);

		return role == SshBuilderRole.Shared
			? shared
			: shared.Concat(provider.GetKeyedServices<T>(SshFeatureRoles.ServiceKey(name, role)));
	}
}
