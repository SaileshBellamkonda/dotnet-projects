// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Authentication;
using GoldBull.Connections.Internal;
using GoldBull.Connections.Paging;
using GoldBull.Connections.Pipeline;
using GoldBull.Http;
using GoldBull.Json.JmesPath;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Connections;

/// <summary>Registers named connections.</summary>
public static class ConnectionServiceCollectionExtensions
{
	// Held in a field so that AddConnections can tell this registration from one of the host and replace it
	private static readonly Func<IServiceProvider, IConnectionSecrets> s_secretsOfHostConfiguration = static provider =>
		new ConnectionSecrets(provider.GetRequiredService<IConfiguration>(), provider.GetServices<ISecretResolver>());

	/// <summary>Adds only the reader of secret references, for a library that has secrets of its own and no connections.</summary>
	/// <param name="services">The services to add to.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The <c>config</c> scheme reads the <see cref="IConfiguration"/> of the services. <see cref="AddConnections"/>, called before or
	/// after, makes it read the configuration given there. A registered <see cref="IConnectionSecrets"/> is kept.
	/// </remarks>
	public static IServiceCollection AddConnectionSecrets(this IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddSingleton(s_secretsOfHostConfiguration);
		return services;
	}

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
		for (int index = services.Count - 1; index >= 0; index--)
		{
			if (services[index] is { IsKeyedService: false } descriptor && ReferenceEquals(descriptor.ImplementationFactory, s_secretsOfHostConfiguration))
			{
				services.RemoveAt(index);
			}
		}

		services.TryAddSingleton<IConnectionSecrets>(provider => new ConnectionSecrets(configuration, provider.GetServices<ISecretResolver>()));

		_ = services.AddOAuth2AccessTokenProvider();
		services.TryAddSingleton(static provider => new ConnectionAccessTokenProvider(
			provider.GetRequiredService<IOAuth2AccessTokenProvider>(), provider.GetRequiredService<IConnectionSecrets>()));
		services.TryAddSingleton<IConnectionAccessTokenProvider>(static provider => provider.GetRequiredService<ConnectionAccessTokenProvider>());
		services.TryAddSingleton<IConnectionRedactor>(static provider => new ConnectionRedactor(
			provider.GetRequiredService<IConnectionSecrets>(), provider.GetRequiredService<ConnectionAccessTokenProvider>()));
		services.TryAddSingleton(static provider => new ConnectionAuthenticators(
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<ConnectionAccessTokenProvider>(),
			provider.GetServices<IConnectionAuthenticator>()));

		services.TryAddSingleton(static provider => new ConnectionHttpClientProvider(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionSecrets>(),
			provider.GetRequiredService<ConnectionAuthenticators>(),
			provider.GetServices<IRateLimitHintParser>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System));

		services.TryAddSingleton<IConnectionHttpClientProvider>(static provider => provider.GetRequiredService<ConnectionHttpClientProvider>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionTester, HttpConnectionTester>(static provider => new HttpConnectionTester(
			provider.GetRequiredService<ConnectionHttpClientProvider>(), provider.GetService<TimeProvider>() ?? TimeProvider.System)));

		_ = services.AddJmesPath();
		services.TryAddSingleton<IConnectionPager>(static provider => new ConnectionPager(
			provider.GetRequiredService<IConnectionHttpClientProvider>(), provider.GetRequiredService<IJmesPathEngine>()));

		// The host validates this at start, which is when an unknown authentication kind, a bad limit or an unusable proxy stops it
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<ConnectionStartOptions>, ConnectionStartCheck>(
			provider => new ConnectionStartCheck(configuration, provider.GetRequiredService<ConnectionAuthenticators>())));
		_ = services.AddOptions<ConnectionStartOptions>().ValidateOnStart();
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

	/// <summary>Adds an authentication kind, or replaces the built-in one of its <see cref="IConnectionAuthenticator.Kind"/>.</summary>
	/// <typeparam name="TAuthenticator">The authenticator, created once by the container.</typeparam>
	/// <param name="services">The services to add to.</param>
	/// <returns><paramref name="services"/> for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	public static IServiceCollection AddConnectionAuthenticator<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TAuthenticator>(
		this IServiceCollection services)
		where TAuthenticator : class, IConnectionAuthenticator
	{
		ArgumentNullException.ThrowIfNull(services);

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IConnectionAuthenticator, TAuthenticator>());
		return services;
	}
}
