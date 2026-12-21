// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of a deployment with a breaking script against a real PostgreSQL server; see <see cref="BreakFolder"/> for the
/// scripts.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a constant of the tests.")]
public sealed class GroupDeploymentTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	[Fact]
	public async Task ApplyAsync_RepairFails_RollsBackTheBreakToo_AndReportsOnlyWhatStayedAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(" SELECT 1 / 0;");

		DeploymentResult result = await new DeploymentRunner(folder.Source, database).ApplyAsync([], cancellationToken);

		Assert.Equal(["base/00001", "extra/00001"], result.Applied.Select(static script => script.Id));
		Assert.NotNull(result.Failure);
		Assert.Equal("extra/00002", result.Failure.Script.Id);
		Assert.Equal("22012", result.Failure.SqlState);
		Assert.Equal(["base/00002", "extra/00002"], result.Failure.Group.Select(static script => script.Id));
		Assert.True(await IsTrueAsync(
			database,
			"SELECT base.get_version() = 1 AND extra.get_version() = 1 AND to_regclass('base.second') IS NULL AND to_regnamespace('other') IS NULL",
			cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_UnselectedSchemaThatTheBreakHits_IsRepairedAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new();
		DeploymentRunner runner = new(folder.Source, database);
		await InstallFirstScriptsAsync(database, folder, cancellationToken);

		DeploymentPlan plan = await runner.PlanAsync(["other"], cancellationToken);
		DeploymentResult result = await runner.ApplyAsync(["other"], cancellationToken);

		Assert.Equal(["extra/00002"], plan.Forced);
		Assert.Equal([2, 1], plan.Groups.Select(static group => group.Count));
		Assert.Null(result.Failure);
		Assert.Equal(["base/00002", "extra/00002", "other/00001"], result.Applied.Select(static script => script.Id));
		Assert.True(await IsTrueAsync(database, "SELECT extra.get_version() = 2", cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_NamedSchemaPastABreak_IsRefusedAndChangesNothingAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new();
		DeploymentRunner runner = new(folder.Source, database);
		await runner.ApplyAsync(["base"], cancellationToken);

		DeploymentResult result = await runner.ApplyAsync(["extra"], cancellationToken);

		Assert.NotNull(result.Refusal);
		Assert.Contains("base/00002", result.Refusal, StringComparison.Ordinal);
		Assert.Empty(result.Applied);
		Assert.True(await IsTrueAsync(database, "SELECT to_regnamespace('extra') IS NULL", cancellationToken));
	}

	[Fact]
	public async Task ApplyAsync_EverySchemaPastABreak_LeavesTheSchemaOutWithANoticeAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new();
		DeploymentRunner runner = new(folder.Source, database);
		await runner.ApplyAsync(["base"], cancellationToken);

		DeploymentResult result = await runner.ApplyAsync([], cancellationToken);

		Assert.Null(result.Refusal);
		Assert.Null(result.Failure);
		Assert.Equal(["other/00001"], result.Applied.Select(static script => script.Id));
		Assert.Contains("'extra'", Assert.Single(result.Notices), StringComparison.Ordinal);
		Assert.True(await IsTrueAsync(database, "SELECT to_regnamespace('extra') IS NULL", cancellationToken));
	}

	// The repair script ends the transaction of its group. The runner cannot undo that, so it stops and says so.
	[Theory]
	[InlineData(" COMMIT;", "")]
	[InlineData(" ROLLBACK;", "")]
	[InlineData(" COMMIT AND CHAIN;", "")]
	[InlineData(" COMMIT; SELECT 1 / 0;", "22012")]
	public async Task ApplyAsync_ScriptThatEndsItsTransaction_StopsAndClaimsNothingOfTheGroupAsync(string tail, string sqlState)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(tail);

		DeploymentResult result = await new DeploymentRunner(folder.Source, database).ApplyAsync([], cancellationToken);

		Assert.Equal(["base/00001", "extra/00001"], result.Applied.Select(static script => script.Id));
		Assert.NotNull(result.Failure);
		Assert.True(result.Failure.EndedTransaction);
		Assert.Equal("extra/00002", result.Failure.Script.Id);
		Assert.Equal(sqlState, result.Failure.SqlState);
		Assert.Equal(["base/00002", "extra/00002"], result.Failure.Group.Select(static script => script.Id));
		Assert.True(await IsTrueAsync(database, "SELECT to_regnamespace('other') IS NULL", cancellationToken));
	}

	// The second run waits for the lock, reads the versions after it and finds nothing left of the group.
	[Fact]
	public async Task ApplyAsync_TwoRunsAtOnceWithABreak_RunTheGroupOnceAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(" SELECT pg_sleep(1);");
		DeploymentRunner runner = new(folder.Source, database);
		await InstallFirstScriptsAsync(database, folder, cancellationToken);

		DeploymentResult[] results = await Task.WhenAll(runner.ApplyAsync([], cancellationToken), runner.ApplyAsync([], cancellationToken));

		Assert.All(results, static result => Assert.Null(result.Failure));
		Assert.Equal([0, 3], results.Select(static result => result.Applied.Count).Order());
	}

	// A database from before the break: base and extra at version 1.
	private static async Task InstallFirstScriptsAsync(string database, BreakFolder folder, CancellationToken cancellationToken)
	{
		foreach (string schema in new[] { "base", "extra" })
		{
			await RunAsync(database, folder.Source.ReadScript(schema + "/00001-step.pgsql"), cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<bool> IsTrueAsync(string database, string sql, CancellationToken cancellationToken) =>
		(bool)(await RunAsync(database, sql, cancellationToken).ConfigureAwait(false))!;

	private static async Task<object?> RunAsync(string database, string sql, CancellationToken cancellationToken)
	{
		NpgsqlConnection connection = new(database);
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}
}
