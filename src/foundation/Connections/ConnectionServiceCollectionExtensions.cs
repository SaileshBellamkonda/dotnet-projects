// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using GoldBull.Connections.Internal;

namespace GoldBull.Connections;

/// <summary>Registers named connections.</summary>
public static class ConnectionServiceCollectionExtensions
{
	/// <summary>Adds the source of the connections that the configuration defines and the reader of their secrets.</summary>
	/// <param name="services">The services to add to.</param>
	/// <param name="configuration">The configuration that holds the <c>Connections</c> section.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public static IServiceCollection AddConnections(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		services.TryAddSingleton<IConnectionSource>(static _ => new ConfigurationConnectionSource());
		services.TryAddSingleton<IConnectionSecrets>(static _ => new ConnectionSecrets());
		return services;
	}

	/// <summary>Adds a resolver for the secret references of one more scheme.</summary>
	/// <typeparam name="TResolver">The resolver.</typeparam>
	/// <param name="services">The services to add to.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddSecretResolver<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TResolver>(
		this IServiceCollection services)
		where TResolver : class, ISecretResolver
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddEnumerable(ServiceDescriptor.Singleton<ISecretResolver, TResolver>());
		return services;
	}
}
