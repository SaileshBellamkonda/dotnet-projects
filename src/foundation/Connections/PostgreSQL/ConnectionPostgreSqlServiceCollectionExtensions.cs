// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.PostgreSQL.Internal;
using GoldBull.Http;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Registers the PostgreSQL token store.</summary>
public static class ConnectionPostgreSqlServiceCollectionExtensions
{
	/// <summary>Keeps OAuth2 tokens in PostgreSQL, in place of any other <see cref="IOAuth2TokenStore"/>.</summary>
	/// <param name="services">The services to add to.</param>
	/// <param name="configureOptions">Sets the namespace and the keys.</param>
	/// <param name="npgsqlDataSourceServiceKey">The key of the registered data source, or <see langword="null"/> for the one without a key.</param>
	/// <returns>The same services for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configureOptions"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the store was registered before with other settings.</exception>
	/// <remarks>
	/// <para>
	/// The database holds the <c>core</c> and <c>connections</c> schemas of the scripts in the package. The keys are secret references,
	/// read with <see cref="IConnectionSecrets"/>, which this registers when the host has not.
	/// </para>
	/// <para>
	/// The host does not start when the store cannot be used: the namespace is empty, a key does not resolve or is not 32 bytes, the
	/// database cannot be reached, the schema is missing, a kept token does not decrypt, or another <see cref="IOAuth2TokenStore"/>
	/// was registered afterwards.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddPostgreSqlOAuth2TokenStore(
		this IServiceCollection services,
		Action<PostgreSqlOAuth2TokenStoreOptions> configureOptions,
		string? npgsqlDataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		// The delegates of two registrations cannot be compared, so what they set is
		PostgreSqlOAuth2TokenStoreOptions requested = new();
		configureOptions(requested);
		TokenStoreRegistration registration = new(
			requested.Namespace, requested.EncryptionKey, requested.PreviousEncryptionKey, string.IsNullOrWhiteSpace(npgsqlDataSourceServiceKey) ? null : npgsqlDataSourceServiceKey);

		ServiceDescriptor? earlier = services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(TokenStoreRegistration));
		if (earlier is null)
		{
			_ = services.AddSingleton(registration);
		}
		else if (!registration.Equals(earlier.ImplementationInstance))
		{
			throw new InvalidOperationException("The PostgreSQL token store is already registered with other settings. A host has one token store.");
		}

		_ = services.AddOptions<PostgreSqlOAuth2TokenStoreOptions>().Configure(configureOptions);
		_ = services.AddConnectionSecrets();
		_ = services.RemoveAll<IOAuth2TokenStore>();
		_ = services.AddSingleton<IOAuth2TokenStore>(static provider =>
		{
			PostgreSqlOAuth2TokenStoreOptions options = provider.GetRequiredService<IOptions<PostgreSqlOAuth2TokenStoreOptions>>().Value;
			string? serviceKey = provider.GetRequiredService<TokenStoreRegistration>().DataSourceServiceKey;
			NpgsqlDataSource dataSource = serviceKey is null
				? provider.GetRequiredService<NpgsqlDataSource>()
				: provider.GetRequiredKeyedService<NpgsqlDataSource>(serviceKey);

			return new PostgreSqlOAuth2TokenStore(dataSource, serviceKey, options, provider.GetRequiredService<IConnectionSecrets>());
		});
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, TokenStoreStartCheck>());
		return services;
	}
}
