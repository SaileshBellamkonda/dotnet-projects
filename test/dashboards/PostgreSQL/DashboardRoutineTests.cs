// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Dashboards.PostgreSQL;

/// <summary>The routines check the tenant, the user and the roles they are given.</summary>
[Collection(nameof(DashboardDatabaseCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public type.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Fixed text and this repository's scripts; nothing is user input.")]
public sealed class DashboardRoutineTests(DashboardDatabaseFixture fixture)
{
	private const string NOT_FOUND = "DB002";
	private const string CONFLICT = "DB001";

	private static readonly Sql.User _owner = new("ann");
	private static readonly Sql.User _stranger = new("bob", Roles: ["ops"]);

	private readonly string _tenant = Sql.NewTenant();

	private NpgsqlDataSource Database => fixture.DataSource;

	[Fact]
	[Trait("Case", "TC-STORE-004")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStranger_FindsNothingThroughAnyRoutine_AndChangesNothing()
	{
		Guid id = await Sql.CreateAsync(Database, _tenant, _owner).ConfigureAwait(true);

		Assert.Empty(await Sql.ListAsync(Database, _tenant, _stranger).ConfigureAwait(true));
		Assert.Empty(await Sql.GetAsync(Database, _tenant, _stranger, id).ConfigureAwait(true));
		Assert.Empty(await Sql.RevisionAsync(Database, _tenant, _stranger, id).ConfigureAwait(true));
		await AssertRefusedAsync(() => Sql.UpdateAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.DeleteAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.SharesAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.ShareAsync(Database, _tenant, _stranger, id, null, "edit")).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.PreferAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.RevisionsAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);

		object[] kept = Assert.Single(await Sql.GetAsync(Database, _tenant, _owner, id).ConfigureAwait(true));
		Assert.Equal(["Board", 1L], kept[..2]);
		Assert.Empty(await Sql.SharesAsync(Database, _tenant, _owner, id).ConfigureAwait(true));
	}

	[Theory]
	[Trait("Case", "TC-STORE-005")]
	[InlineData("ops")]
	[InlineData(null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AViewShare_ReadsOnly(string? role)
	{
		Guid id = await Sql.CreateAsync(Database, _tenant, _owner).ConfigureAwait(true);
		_ = await Sql.ShareAsync(Database, _tenant, _owner, id, role, "view").ConfigureAwait(true);

		object[] seen = Assert.Single(await Sql.GetAsync(Database, _tenant, _stranger, id).ConfigureAwait(true));

		Assert.Equal("view", seen[2]);
		await AssertRefusedAsync(() => Sql.UpdateAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.DeleteAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.SharesAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
	}

	[Fact]
	[Trait("Case", "TC-STORE-005")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEditShare_Writes_ButNeitherDeletesNorShares()
	{
		Guid id = await Sql.CreateAsync(Database, _tenant, _owner).ConfigureAwait(true);
		_ = await Sql.ShareAsync(Database, _tenant, _owner, id, "ops", "edit").ConfigureAwait(true);

		_ = await Sql.UpdateAsync(Database, _tenant, _stranger, id).ConfigureAwait(true);

		Assert.Equal(["Changed", 2L, "edit", "bob"], Assert.Single(await Sql.GetAsync(Database, _tenant, _stranger, id).ConfigureAwait(true)));
		await AssertRefusedAsync(() => Sql.DeleteAsync(Database, _tenant, _stranger, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.ShareAsync(Database, _tenant, _stranger, id, null, "edit")).ConfigureAwait(true);
		Assert.Empty(await Sql.ListAsync(Database, _tenant, new Sql.User("carl", Roles: ["Ops", "sales"])).ConfigureAwait(true));
	}

	[Fact]
	[Trait("Case", "TC-STORE-006")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OfTwoUpdatesFromOneVersion_TheLaterConflicts()
	{
		Guid id = await Sql.CreateAsync(Database, _tenant, _owner).ConfigureAwait(true);
		NpgsqlConnection first = await Database.OpenConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using (first.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await first.BeginTransactionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				using NpgsqlCommand update = new($"CALL dashboards.sp_update_dashboard('{_tenant}', '{_owner.Issuer}', 'ann', '{{}}'::text[], false, '{id}', 1, 'First', '', '{{}}'::jsonb, 1, 20)", first, transaction);
				_ = await update.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

				Task<List<object[]>> second = Sql.UpdateAsync(Database, _tenant, _owner, id, 1, "Second");
				await transaction.CommitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

				PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => second).ConfigureAwait(true);
				Assert.Equal(CONFLICT, exception.SqlState);
			}
		}

		Assert.Equal(["First", 2L], Assert.Single(await Sql.GetAsync(Database, _tenant, _owner, id).ConfigureAwait(true))[..2]);
	}

	[Fact]
	[Trait("Case", "TC-STORE-007")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AChange_NamesThePerson_AndADeletedDashboardIsKeptButNotFound()
	{
		Guid id = await Sql.CreateAsync(Database, _tenant, _owner).ConfigureAwait(true);
		_ = await Sql.UpdateAsync(Database, _tenant, new Sql.User("root", Administrator: true), id).ConfigureAwait(true);
		_ = await Sql.DeleteAsync(Database, _tenant, _owner, id).ConfigureAwait(true);

		Assert.Empty(await Sql.ListAsync(Database, _tenant, _owner).ConfigureAwait(true));
		Assert.Empty(await Sql.GetAsync(Database, _tenant, _owner, id).ConfigureAwait(true));
		await AssertRefusedAsync(() => Sql.UpdateAsync(Database, _tenant, _owner, id, 2)).ConfigureAwait(true);

		object[] row = Assert.Single(await Sql.CallAsync(Database, "SELECT created_by, updated_by, is_active FROM dashboards.dashboards WHERE id = @id", _tenant, _owner, id).ConfigureAwait(true));
		Assert.Equal(["ann", "ann", false], row);
		object[] revision = Assert.Single(await Sql.CallAsync(Database, "SELECT created_by FROM dashboards.dashboard_revisions WHERE dashboard_id = @id AND version = 2", _tenant, _owner, id).ConfigureAwait(true));
		Assert.Equal("root", revision[0]);
	}

	[Fact]
	[Trait("Case", "TC-STORE-008")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnotherTenant_SeesNothing_NotEvenAsAdministrator()
	{
		Guid id = await Sql.CreateAsync(Database, _tenant, _owner).ConfigureAwait(true);
		_ = await Sql.ShareAsync(Database, _tenant, _owner, id, null, "edit").ConfigureAwait(true);
		string other = Sql.NewTenant();
		Sql.User administrator = _owner with { Administrator = true };

		Assert.Empty(await Sql.ListAsync(Database, other, administrator).ConfigureAwait(true));
		Assert.Empty(await Sql.GetAsync(Database, other, administrator, id).ConfigureAwait(true));
		await AssertRefusedAsync(() => Sql.UpdateAsync(Database, other, administrator, id)).ConfigureAwait(true);
		await AssertRefusedAsync(() => Sql.DeleteAsync(Database, other, administrator, id)).ConfigureAwait(true);
	}

	private static async Task AssertRefusedAsync(Func<Task<List<object[]>>> call)
	{
		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(call).ConfigureAwait(false);

		Assert.Equal(NOT_FOUND, exception.SqlState);
	}
}
