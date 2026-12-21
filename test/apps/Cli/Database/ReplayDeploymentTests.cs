// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Process tests of <c>--replay</c> against a real PostgreSQL server; see <see cref="BreakFolder"/> for the scripts.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReplayDeploymentTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	[Fact]
	public async Task PlanAndApply_Replay_InstallsTheSchemaAndSaysThatAFunctionCanStillFailAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new();
		await ToolProcess.RunAsync(database, "apply", "--schema", "base", "--path", folder.Path);

		ToolRun plan = await ToolProcess.RunAsync(database, "plan", "--replay", "--path", folder.Path);
		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--replay", "--path", folder.Path);
		ToolRun status = await ToolProcess.RunAsync(database, "status", "--path", folder.Path);

		Assert.Equal(0, plan.ExitCode);
		Assert.Equal(
			"extra/00001-step.pgsql (replay)\n+ extra/00002-step.pgsql (replay)\nother/00001-step.pgsql\n",
			plan.Output);
		Assert.Empty(plan.Error);
		Assert.Equal(0, apply.ExitCode);
		Assert.Contains("applied extra/00002-step.pgsql\n", apply.Output, StringComparison.Ordinal);
		Assert.StartsWith("notice: the schema 'extra' was replayed", apply.Error, StringComparison.Ordinal);
		Assert.Contains("fail when it is called", apply.Error, StringComparison.Ordinal);
		Assert.Matches("extra +2 +2", status.Output);
	}

	// A lock, a missing right, a read-only server and a guard of a script say nothing about replay.
	[Theory]
	[InlineData("55P03")]
	[InlineData("42501")]
	[InlineData("25006")]
	[InlineData("SV002")]
	public async Task Apply_ReplayStoppedForAnotherReason_DoesNotCallTheSchemaImpossibleToReplayAsync(string sqlState)
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new($" DO $x$ BEGIN RAISE EXCEPTION 'stop' USING ERRCODE = '{sqlState}'; END $x$;");
		await ToolProcess.RunAsync(database, "apply", "--schema", "base", "--path", folder.Path);

		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--replay", "--path", folder.Path);

		Assert.Equal(1, apply.ExitCode);
		Assert.Contains(sqlState, apply.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("replayed on this database", apply.Error, StringComparison.Ordinal);
	}

	// The failing script of the replay transaction is one that is not replayed.
	[Fact]
	public async Task Apply_NeededScriptOfAReplayFails_DoesNotBlameTheReplayAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new();
		await File.WriteAllTextAsync(
			Path.Combine(folder.Path, "schemas.json"),
			"""
			{
				"base/00001": {},
				"base/00002": { "breaks": ["extra/00002"] },
				"extra/00001": { "requires": ["base/00001"] },
				"extra/00002": { "requires": ["base/00002", "other/00001"] },
				"other/00001": { "requires": ["base/00002"] }
			}
			""",
			TestContext.Current.CancellationToken);
		await File.WriteAllTextAsync(Path.Combine(folder.Path, "other", "00001-step.pgsql"), "SELECT 1 / 0;", TestContext.Current.CancellationToken);
		await ToolProcess.RunAsync(database, "apply", "--schema", "base", "--path", folder.Path);

		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--replay", "--path", folder.Path);

		Assert.Equal(1, apply.ExitCode);
		Assert.Contains("other/00001-step.pgsql failed", apply.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("replayed on this database", apply.Error, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Apply_RejectedReplayOfAnInstalledSchema_DoesNotAskForAFullScriptAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new();
		string schemaFile = Path.Combine(folder.Path, "schemas.json");
		string second = Path.Combine(folder.Path, "extra", "00002-step.pgsql");
		File.Delete(second);
		await File.WriteAllTextAsync(
			schemaFile,
			"""{ "base/00001": {}, "base/00002": {}, "extra/00001": { "requires": ["base/00001"] }, "other/00001": { "requires": ["base/00002"] } }""",
			cancellationToken);
		await ToolProcess.RunAsync(database, "apply", "--path", folder.Path);
		await File.WriteAllTextAsync(
			schemaFile,
			"""
			{
				"base/00001": {},
				"base/00002": { "breaks": ["extra/00003"] },
				"extra/00001": { "requires": ["base/00001"] },
				"extra/00002": {},
				"extra/00003": { "requires": ["base/00002"] },
				"other/00001": { "requires": ["base/00002"] }
			}
			""",
			cancellationToken);
		await File.WriteAllTextAsync(second, "SELECT 1 / 0;", cancellationToken);
		await File.WriteAllTextAsync(Path.Combine(folder.Path, "extra", "00003-step.pgsql"), "SELECT 1;", cancellationToken);

		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--replay", "--path", folder.Path);

		Assert.Equal(1, apply.ExitCode);
		Assert.Contains("the schema 'extra' cannot be replayed on this database", apply.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("full-install", apply.Error, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Apply_ReplayThatTheServerRejects_ChangesNothingAndSaysSoAsync()
	{
		string database = await server.CreateDatabaseAsync(TestContext.Current.CancellationToken);
		using BreakFolder folder = new(" SELECT 1 / 0;");
		await ToolProcess.RunAsync(database, "apply", "--schema", "base", "--path", folder.Path);

		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--replay", "--path", folder.Path);
		ToolRun status = await ToolProcess.RunAsync(database, "status", "--path", folder.Path);

		Assert.Equal(1, apply.ExitCode);
		Assert.Equal("0 scripts applied.\n", apply.Output);
		Assert.Contains("22012", apply.Error, StringComparison.Ordinal);
		Assert.Contains("the schema 'extra' cannot be replayed on this database and needs a full-install script", apply.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("was replayed", apply.Error, StringComparison.Ordinal);
		Assert.Matches("extra +0 +2", status.Output);
	}
}
