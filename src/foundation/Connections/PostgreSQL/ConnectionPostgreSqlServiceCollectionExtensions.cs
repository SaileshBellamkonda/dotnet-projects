// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
	public static IServiceCollection AddPostgreSqlOAuth2TokenStore(
		this IServiceCollection services,
		Action<PostgreSqlOAuth2TokenStoreOptions> configureOptions,
		string? npgsqlDataSourceServiceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configureOptions);

		_ = services.AddOptions<PostgreSqlOAuth2TokenStoreOptions>().Configure(configureOptions);
		_ = services.RemoveAll<IOAuth2TokenStore>();
		_ = services.AddSingleton<IOAuth2TokenStore, PostgreSqlOAuth2TokenStore>();
		return services;
	}
}
