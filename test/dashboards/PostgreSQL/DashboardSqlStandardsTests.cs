// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Holds the tables of the schema to the rules of <c>docs/dev/sql.md</c>.</summary>
[Collection(nameof(DashboardDatabaseCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
public sealed class DashboardSqlStandardsTests(DashboardDatabaseFixture fixture)
{
	private const string TABLES = "SELECT relname::text FROM pg_class WHERE relnamespace = 'dashboards'::regnamespace AND relkind IN ('r', 'p')";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSchema_HoldsTheFourTables_EachWithAComment()
	{
		List<string> tables = await Catalog.TextsAsync(fixture.DataSource, TABLES + " ORDER BY 1").ConfigureAwait(true);

		Assert.Equal(["dashboard_revisions", "dashboard_shares", "dashboards", "user_dashboard_settings"], tables);
		Assert.Empty(await Catalog.TextsAsync(fixture.DataSource, TABLES + " AND obj_description(oid, 'pg_class') IS NULL").ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OnlyTheAppendOnlyTable_HasNoUpdateTrigger()
		=> Assert.Equal(["dashboard_revisions"], await Catalog.TextsAsync(
			fixture.DataSource,
			TABLES + " AND NOT EXISTS (SELECT 1 FROM information_schema.triggers WHERE trigger_schema = 'dashboards' AND event_object_table = relname AND event_manipulation = 'UPDATE')").ConfigureAwait(true));
}
