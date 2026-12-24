// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	public static INetTillerBuilder UsePostgreSqlArchive(this INetTillerBuilder builder, string? dataSourceServiceKey = null, Action<ConfigArchiveOptions>? configure = null) =>
		throw new NotImplementedException();
}
