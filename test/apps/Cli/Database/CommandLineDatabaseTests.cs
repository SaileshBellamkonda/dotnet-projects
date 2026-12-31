// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Process tests of the commands against a real PostgreSQL server.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandLineDatabaseTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	[Fact]
	public async Task Commands_EmptyDatabase_StatusPlanApplyStatusAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);

		ToolRun before = await ToolProcess.RunAsync(database, "status", "--schema", "logging");
		ToolRun plan = await ToolProcess.RunAsync(database, "plan", "--schema", "logging");
		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--schema", "logging");
		ToolRun after = await ToolProcess.RunAsync(database, "status", "--schema", "logging");
		ToolRun again = await ToolProcess.RunAsync(database, "apply", "--schema", "logging");
		ToolRun emptyPlan = await ToolProcess.RunAsync(database, "plan", "--schema", "logging");

		Assert.All([before, plan, apply, after, again, emptyPlan], static run =>
		{
			Assert.Equal(0, run.ExitCode);
			Assert.Empty(run.Error);
		});
		Assert.Equal("schema       installed  available\ncore                 0          1\nlogging              0          5\n", before.Output);
		Assert.Equal("core/00001-baseline.pgsql\nlogging/00001-baseline.pgsql\nlogging/00002-search.pgsql\nlogging/00003-query-audit-truncate.pgsql\nlogging/00004-retention.pgsql\nlogging/00005-checkpoints.pgsql\n", plan.Output);
		Assert.Equal("applied core/00001-baseline.pgsql\napplied logging/00001-baseline.pgsql\napplied logging/00002-search.pgsql\napplied logging/00003-query-audit-truncate.pgsql\napplied logging/00004-retention.pgsql\napplied logging/00005-checkpoints.pgsql\n6 scripts applied.\n", apply.Output);
		Assert.Equal("schema       installed  available\ncore                 1          1\nlogging              5          5\n", after.Output);
		Assert.Equal("No pending scripts.\n", again.Output);
		Assert.Equal("No pending scripts.\n", emptyPlan.Output);
	}

	[Fact]
	public async Task Connection_OptionWinsOverTheVariableAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);

		ToolRun run = await ToolProcess.RunAsync("Host=127.0.0.1;Port=1", "plan", "--schema", "core", "--connection", database);

		Assert.Equal(0, run.ExitCode);
		Assert.Equal("core/00001-baseline.pgsql\n", run.Output);
	}

	[Fact]
	public async Task Apply_FailingScriptOfAFolder_ReportsItAndWhatRanBeforeAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		DirectoryInfo folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");
		try
		{
			// The raised message holds a line break: the report stays one line.
			Directory.CreateDirectory(Path.Combine(folder.FullName, "demo"));
			await File.WriteAllTextAsync(Path.Combine(folder.FullName, "schemas.json"), """{ "demo/00001": {}, "demo/00002": {} }""", TestContext.Current.CancellationToken);
			await File.WriteAllTextAsync(Path.Combine(folder.FullName, "demo", "00001-first.pgsql"), "SELECT 1;", TestContext.Current.CancellationToken);
			await File.WriteAllTextAsync(
				Path.Combine(folder.FullName, "demo", "00002-second.pgsql"),
				"DO $$ BEGIN RAISE EXCEPTION E'guard\\ntext' USING ERRCODE = 'SV001'; END $$;",
				TestContext.Current.CancellationToken);

			ToolRun run = await ToolProcess.RunAsync(database, "apply", "--path", folder.FullName);

			Assert.Equal(1, run.ExitCode);
			Assert.Equal("applied demo/00001-first.pgsql\n1 script applied.\n", run.Output);
			Assert.Equal("error: demo/00002-second.pgsql failed and was rolled back: SV001: guard text\n", run.Error);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	public async Task PlanAndApply_SchemaPastABreak_IsRefusedWhenNamedAndLeftOutOtherwiseAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new();
		await ToolProcess.RunAsync(database, "apply", "--schema", "base", "--path", folder.Path);

		ToolRun named = await ToolProcess.RunAsync(database, "apply", "--schema", "extra", "--path", folder.Path);
		ToolRun plan = await ToolProcess.RunAsync(database, "plan", "--path", folder.Path);
		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--path", folder.Path);

		Assert.Equal(1, named.ExitCode);
		Assert.Empty(named.Output);
		Assert.StartsWith("error: ", named.Error, StringComparison.Ordinal);
		Assert.Contains("base/00002", named.Error, StringComparison.Ordinal);
		Assert.Equal("other/00001-step.pgsql\n", plan.Output);
		Assert.Equal("applied other/00001-step.pgsql\n1 script applied.\n", apply.Output);
		Assert.All([plan, apply], static run =>
		{
			Assert.Equal(0, run.ExitCode);
			Assert.StartsWith("notice: ", run.Error, StringComparison.Ordinal);
			Assert.Contains("'extra'", run.Error, StringComparison.Ordinal);
			Assert.Contains("base/00002", run.Error, StringComparison.Ordinal);
		});
	}

	[Fact]
	public async Task PlanAndApply_BreakThatFails_ShowTheTransactionAndTheForcedRepairAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new(" SELECT 1 / 0;");
		await ToolProcess.RunAsync(database, "apply", "--schema", "extra", "--path", folder.Path);

		// The repair failed with its group, so only the first scripts are installed.
		ToolRun plan = await ToolProcess.RunAsync(database, "plan", "--schema", "other", "--path", folder.Path);
		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--schema", "other", "--path", folder.Path);

		Assert.Equal("base/00002-step.pgsql\n+ extra/00002-step.pgsql (forced repair)\nother/00001-step.pgsql\n", plan.Output);
		Assert.Equal(1, apply.ExitCode);
		Assert.Equal("0 scripts applied.\n", apply.Output);
		Assert.Equal(
			"error: extra/00002-step.pgsql failed: 22012: division by zero. Its transaction was rolled back, so none of these ran: "
				+ "base/00002-step.pgsql, extra/00002-step.pgsql\n",
			apply.Error);
	}

	[Fact]
	public async Task Apply_ScriptThatCommits_SaysThatItsWorkMayBeCommittedAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new(" COMMIT;");

		ToolRun run = await ToolProcess.RunAsync(database, "apply", "--schema", "extra", "--path", folder.Path);

		Assert.Equal(1, run.ExitCode);
		Assert.Equal("applied base/00001-step.pgsql\napplied extra/00001-step.pgsql\n2 scripts applied.\n", run.Output);
		Assert.Equal(
			"error: extra/00002-step.pgsql ended its own transaction, so what it did may already be committed. "
				+ "Check the database before the next run. Scripts of its transaction: base/00002-step.pgsql, extra/00002-step.pgsql\n",
			run.Error);
	}

	[Fact]
	public async Task Status_WrongPassword_FailsWithoutThePasswordAsync()
	{
		const string PASSWORD = "wrong-password-7c1f";
		NpgsqlConnectionStringBuilder builder = new(await server.CreateDatabaseAsync(TestContext.Current.CancellationToken)) { Password = PASSWORD };

		ToolRun run = await ToolProcess.RunAsync(builder.ConnectionString, "status");

		Assert.Equal(1, run.ExitCode);
		Assert.Contains("28P01", run.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(PASSWORD, run.Output + run.Error, StringComparison.Ordinal);
	}
}
