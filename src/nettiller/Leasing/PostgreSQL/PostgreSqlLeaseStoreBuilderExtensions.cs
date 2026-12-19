// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>
/// Extension methods that select the PostgreSQL store as the store behind the lease coordinator of the container.
/// </summary>
/// <remarks>
/// <para>
/// The verb belongs to the same exclusive seam as <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}(INetTillerBuilder)"/> (<see cref="FeatureSeams.LEASE_COORDINATOR"/>): the container has one lease coordinator, so the last
/// selection of a lease store or of a lease coordinator wins. The feature log names this package as the owner of the selection.
/// </para>
/// </remarks>
public static class PostgreSqlLeaseStoreBuilderExtensions
{
	/// <summary>The owner the verb of this package records in the feature log: the full name of the assembly that defines it.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Leasing.PostgreSQL";

	/// <summary>Uses a <see cref="PostgreSqlLeaseStore"/> as the store behind the lease coordinator, so that the session limit of a device holds across every worker process that shares the database.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <param name="dataSourceServiceKey">The service key of the <see cref="NpgsqlDataSource"/> of the database, or <see langword="null"/> (the default) or white space for the data source registered without a key.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The host registers the data source; this verb never builds a connection string. The call removes every registration of <see cref="IDeviceLeaseStore"/> and of <see cref="IDeviceLeaseCoordinator"/>, and the store
	/// belongs to the whole container, shared by every credential domain.
	/// </para>
	/// <para>
	/// The database needs the scripts of <c>database/postgresql/core</c> and then of <c>database/postgresql/nettiller</c>. Nothing is checked at start: the first use of the store checks the version of the schema, and
	/// while the database is not ready, operations that change a device fail and operations that only read run under the limit of their own process. A host that wants to fail its start instead calls
	/// <see cref="PostgreSqlLeaseStore.EnsureSchemaAsync"/> itself.
	/// </para>
	/// </remarks>
	public static INetTillerBuilder UsePostgreSqlLeaseStore(this INetTillerBuilder builder, string? dataSourceServiceKey = null) =>
		builder.UseLeaseStore(OWNER, provider => new PostgreSqlLeaseStore(
			string.IsNullOrWhiteSpace(dataSourceServiceKey) ? provider.GetRequiredService<NpgsqlDataSource>() : provider.GetRequiredKeyedService<NpgsqlDataSource>(dataSourceServiceKey)));
}
