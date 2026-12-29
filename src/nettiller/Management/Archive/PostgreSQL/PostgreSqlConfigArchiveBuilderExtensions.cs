// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// Extension methods on the NetTiller builder that keep the configuration archive in PostgreSQL.
/// </summary>
public static class PostgreSqlConfigArchiveBuilderExtensions
{
	/// <summary>Uses a <see cref="PostgreSqlConfigArchiveStore"/> as the configuration archive.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="dataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/> of the database, or <see langword="null"/> (the default) or white space for the data source registered without a key.</param>
	/// <param name="configure">Changes the archive options, or <see langword="null"/> to keep the defaults.</param>
	/// <param name="maxVersionsPerDevice">The number of versions to keep for each source of a device (<see cref="PostgreSqlConfigArchiveStore.MaxVersionsPerDevice"/>), or 0 (the default) to keep all.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxVersionsPerDevice"/> is negative.</exception>
	/// <remarks>
	/// The host registers the data source; this verb never builds a connection string. Nothing is checked at start: the first call of the store checks the version of the schema.
	/// A host that wants to fail its start instead calls <see cref="PostgreSqlConfigArchiveStore.EnsureSchemaAsync"/> itself.
	/// </remarks>
	public static INetTillerBuilder UsePostgreSqlArchive(this INetTillerBuilder builder, string? dataSourceServiceKey = null, Action<ConfigArchiveOptions>? configure = null, int maxVersionsPerDevice = 0)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentOutOfRangeException.ThrowIfNegative(maxVersionsPerDevice);

		return builder.UseArchive(
			(provider, options) => new PostgreSqlConfigArchiveStore(
				string.IsNullOrWhiteSpace(dataSourceServiceKey) ? provider.GetRequiredService<NpgsqlDataSource>() : provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceServiceKey),
				options)
			{
				MaxVersionsPerDevice = maxVersionsPerDevice,
			},
			configure);
	}
}
