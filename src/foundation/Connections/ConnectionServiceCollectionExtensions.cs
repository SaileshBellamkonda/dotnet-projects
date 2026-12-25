// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.Connections;

/// <summary>Registers named connections.</summary>
public static class ConnectionServiceCollectionExtensions
{
	/// <summary>Adds the source of the connections that the configuration defines and the reader of their secrets.</summary>
	/// <param name="services">The services to add to.</param>
	/// <param name="configuration">The configuration that holds the <c>Connections</c> section.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A connection is <c>Connections:{name}</c> with <c>Type</c>, an optional list <c>AllowedSteps</c> and any other key as a setting. A setting value
	/// of the form <c>secret:{scheme}:{reference}</c> is resolved each time it is read: <c>env</c> names an environment variable, <c>config</c> a
	/// configuration key and <c>file</c> a file of at most 64 KiB below <c>ConnectionSecrets:FileRoot</c>. A value that starts with <c>secret:</c> without
	/// having that whole form is refused. A resolver added with
	/// <see cref="AddSecretResolver{TResolver}"/> serves its scheme instead of the built in one.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddConnections(this IServiceCollection services, IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configuration);

		services.TryAddSingleton<IConnectionSource>(provider => new ConfigurationConnectionSource(configuration, provider.GetServices<GuardedConnectionType>()));
		services.TryAddSingleton<IConnectionSecrets>(provider => new ConnectionSecrets(configuration, provider.GetServices<ISecretResolver>()));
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
