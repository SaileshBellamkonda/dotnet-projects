// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>Who may call the routines of the schema and reach its tables.</summary>
[Collection(nameof(DashboardDatabaseCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text, the setup guide of this repository and generated role names.")]
public sealed class DashboardPrivilegeTests(DashboardDatabaseFixture fixture)
{
	[Fact]
	[Trait("Case", "TC-STORE-009")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoRoutine_IsExecutableByPublic()
	{
		string role = "probe_" + Guid.NewGuid().ToString("N");
		await SchemaScripts.ExecuteAsync(fixture.DataSource, $"CREATE ROLE {role} NOLOGIN").ConfigureAwait(true);

		List<string> routines = await Catalog.TextsAsync(fixture.DataSource, "SELECT oid::regprocedure::text FROM pg_proc WHERE pronamespace = 'dashboards'::regnamespace").ConfigureAwait(true);
		List<string> open = await Catalog.TextsAsync(
			fixture.DataSource,
			$"SELECT oid::regprocedure::text FROM pg_proc WHERE pronamespace = 'dashboards'::regnamespace AND (NOT prosecdef OR has_function_privilege('{role}', oid, 'EXECUTE'))").ConfigureAwait(true);

		Assert.NotEmpty(routines);
		Assert.Empty(open);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryObject_IsOwnedByTheOwnerRole()
		=> Assert.Empty(await Catalog.TextsAsync(
			fixture.DataSource,
			"""
			SELECT nspname::text FROM pg_namespace WHERE nspname = 'dashboards' AND pg_get_userbyid(nspowner) <> 'goldbull_owner'
			UNION ALL
			SELECT oid::regclass::text FROM pg_class WHERE relnamespace = 'dashboards'::regnamespace AND pg_get_userbyid(relowner) <> 'goldbull_owner'
			UNION ALL
			SELECT oid::regprocedure::text FROM pg_proc WHERE pronamespace = 'dashboards'::regnamespace AND pg_get_userbyid(proowner) <> 'goldbull_owner'
			""").ConfigureAwait(true));

	[Fact]
	[Trait("Case", "TC-STORE-009")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARoleWithTheGrantsOfTheSetupGuide_UsesTheStore_AndCannotReadTheTables()
	{
		string role = "app_" + Guid.NewGuid().ToString("N");
		await SchemaScripts.ExecuteAsync(fixture.DataSource, $"CREATE ROLE {role} NOLOGIN").ConfigureAwait(true);
		await SchemaScripts.ExecuteAsync(fixture.DataSource, (await GuideGrantsAsync().ConfigureAwait(true)).Replace("app_role", role, StringComparison.Ordinal)).ConfigureAwait(true);
		using NpgsqlDataSource application = NpgsqlDataSource.Create(
			new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Options = $"-c role={role}" }.ConnectionString);
		using StoreHost host = new(application);
		CancellationToken token = TestContext.Current.CancellationToken;

		Guid id = await host.CreateAsync().ConfigureAwait(true);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.UpdateAsync(StoreHost.Ann, id, 1, StoreHost.Content(), token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.SetSharesAsync(StoreHost.Ann, id, [new(DashboardPrincipalKind.Role, "ops", DashboardPermission.View)], token).ConfigureAwait(true)).Status);
		Assert.Single((await host.Store.GetSharesAsync(StoreHost.Ann, id, token).ConfigureAwait(true)).Value!);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.SetPreferenceAsync(StoreHost.Ann, id, new(true, true), token).ConfigureAwait(true)).Status);
		Assert.Single((await host.Store.ListAsync(StoreHost.Ann, token).ConfigureAwait(true)).Value!);
		Assert.Equal(2, (await host.Store.ListRevisionsAsync(StoreHost.Ann, id, token).ConfigureAwait(true)).Value!.Count);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.GetRevisionAsync(StoreHost.Ann, id, 1, token).ConfigureAwait(true)).Status);
		Assert.Equal(DashboardStatus.Ok, (await host.Store.DeleteAsync(StoreHost.Ann, id, token).ConfigureAwait(true)).Status);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => SchemaScripts.ExecuteAsync(application, "SELECT count(*) FROM dashboards.dashboards")).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
	}

	private static async Task<string> GuideGrantsAsync()
	{
		string guide = await File.ReadAllTextAsync(
			Path.Combine(SchemaScripts.RepositoryRoot(), "docs", "guide", "database-setup.md"), TestContext.Current.CancellationToken).ConfigureAwait(false);
		int section = guide.IndexOf("\n### Dashboard store role", StringComparison.Ordinal);
		Assert.True(section >= 0, "The setup guide has no heading for the role of the dashboard store.");
		int start = guide.IndexOf("```sql", section, StringComparison.Ordinal) + "```sql".Length;

		return guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)];
	}
}
