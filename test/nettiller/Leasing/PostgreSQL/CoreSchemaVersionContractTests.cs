// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>The core schema: the version contract, and the history table every schema records itself in.</summary>
/// <param name="connectionString">Gives the container's superuser connection string, or skips the test without an engine.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes derive from it.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class CoreSchemaVersionContractTests(Func<string> connectionString) : SchemaVersionContractTests(connectionString)
{
	/// <inheritdoc/>
	protected override string Schema => "core";

	[Fact]
	public async Task HistoryTable_HasTheAgreedColumns()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string names = await ReadTextAsync(database, """
				SELECT string_agg(column_name::TEXT, ',' ORDER BY column_name::TEXT)
				FROM information_schema.columns
				WHERE table_schema = 'core' AND table_name = 'schema_versions'
				""", ct).ConfigureAwait(true);
			string types = await ReadTextAsync(database, """
				SELECT string_agg(column_name::TEXT || ' ' || data_type::TEXT, ',' ORDER BY column_name::TEXT)
				FROM information_schema.columns
				WHERE table_schema = 'core' AND table_name = 'schema_versions' AND column_name IN ('version', 'applied_at')
				""", ct).ConfigureAwait(true);

			Assert.Equal("applied_at,applied_by,schema_name,script,version", names);
			Assert.Equal("applied_at timestamp with time zone,version integer", types);
		}
	}

	[Fact]
	public async Task HistoryTable_IsUniquePerSchemaAndVersion()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string unique = await ReadTextAsync(database, """
				SELECT COALESCE((
					SELECT 'yes' FROM pg_index i
					WHERE i.indrelid = to_regclass('core.schema_versions') AND i.indisunique AND i.indnkeyatts = 2 AND i.indpred IS NULL
						AND (SELECT string_agg(a.attname::TEXT, ',' ORDER BY a.attname::TEXT) FROM pg_attribute a
							WHERE a.attrelid = i.indrelid AND a.attnum = ANY (i.indkey::SMALLINT[])) = 'schema_name,version'
					LIMIT 1), 'no')
				""", ct).ConfigureAwait(true);

			Assert.Equal("yes", unique);
		}
	}

	[Fact]
	public async Task HistoryTable_IsOwnedByTheOwnerRole_AndHasNoTrigger()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await CreateInstalledAsync(ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			string description = await ReadTextAsync(database, """
				SELECT pg_get_userbyid(c.relowner)::TEXT || ' ' ||
					(SELECT count(*) FROM pg_trigger t WHERE t.tgrelid = c.oid AND NOT t.tgisinternal)::TEXT
				FROM pg_class c
				WHERE c.oid = to_regclass('core.schema_versions')
				""", ct).ConfigureAwait(true);

			Assert.Equal("goldbull_owner 0", description);
		}
	}
}

