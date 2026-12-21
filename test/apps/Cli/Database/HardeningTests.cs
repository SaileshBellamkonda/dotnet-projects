// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of a run against a database that holds planted functions or restrictive settings, and of what one script leaves
/// behind for the next one. The runner often connects as a superuser.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HardeningTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	// The planted bodies raise, so a call of them cannot go unnoticed.
	private const string PLANTED = "LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'planted function ran'; END $$";

	// {0} is a role that the test creates; it is neither a superuser nor the connected user.
	[Theory]
	[InlineData("CREATE FUNCTION demo.get_version() RETURNS integer " + PLANTED + "; ALTER FUNCTION demo.get_version() OWNER TO {0}", "owner")]
	[InlineData("CREATE FUNCTION demo.get_version() RETURNS integer " + PLANTED + "; ALTER FUNCTION demo.get_version() OWNER TO goldbull_owner", "SECURITY DEFINER")]
	[InlineData("CREATE FUNCTION demo.get_version() RETURNS bigint " + PLANTED, "integer")]
	[InlineData("CREATE FUNCTION demo.get_version() RETURNS SETOF integer " + PLANTED, "integer")]
	public async Task Commands_UntrustedVersionFunction_AreRefusedAsync(string plant, string reason)
	{
		ArgumentNullException.ThrowIfNull(plant);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		string role = "planter_" + Guid.NewGuid().ToString("N");
		await Sql.RunAsync(
			database,
			$"DO $$ BEGIN IF to_regrole('goldbull_owner') IS NULL THEN CREATE ROLE goldbull_owner NOLOGIN; END IF; END $$; CREATE ROLE {role}; CREATE SCHEMA demo",
			cancellationToken);
		await Sql.RunAsync(database, plant.Replace("{0}", role, StringComparison.Ordinal), cancellationToken);
		using DemoFolder folder = new();

		foreach (string command in new[] { "status", "plan", "apply" })
		{
			using MemoryStream output = new();
			using MemoryStream error = new();

			int exitCode = await DatabaseApplication.RunAsync([command, "--path", folder.Path], database, output, error, cancellationToken);

			string message = Encoding.UTF8.GetString(error.ToArray());
			Assert.Equal(1, exitCode);
			Assert.Empty(output.ToArray());
			Assert.Contains("demo.get_version()", message, StringComparison.Ordinal);
			Assert.Contains(reason, message, StringComparison.Ordinal);
			Assert.DoesNotContain("planted function ran", message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task GetStatusAsync_VersionFunctionOfTheConnectedUser_IsCalledAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		string role = "deployer_" + Guid.NewGuid().ToString("N");
		await Sql.RunAsync(
			database,
			$"CREATE ROLE {role} LOGIN PASSWORD 'deployer'; CREATE SCHEMA demo AUTHORIZATION {role}; "
				+ $"CREATE FUNCTION demo.get_version() RETURNS integer LANGUAGE sql AS 'SELECT 1'; ALTER FUNCTION demo.get_version() OWNER TO {role}",
			cancellationToken);
		NpgsqlConnectionStringBuilder builder = new(database) { Username = role, Password = "deployer" };
		using DemoFolder folder = new();

		IReadOnlyList<SchemaStatus> status = await new DeploymentRunner(folder.Source, builder.ConnectionString).GetStatusAsync([], cancellationToken);

		Assert.Equal([new SchemaStatus("demo", 1, 1)], status);
	}

	// public.hashtextextended(text, integer) matches an unqualified call with the literal 0 better than the built-in one.
	[Fact]
	public async Task ApplyAsync_PlantedFunctionWithABetterSignature_IsNotCalledAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		await Sql.RunAsync(database, "CREATE FUNCTION public.hashtextextended(text, integer) RETURNS bigint " + PLANTED, cancellationToken);
		using DemoFolder folder = new();

		DeploymentResult result = await new DeploymentRunner(folder.Source, database).ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Single(result.Applied);
	}

	// The commit takes longer than the command timeout of the connection string.
	[Fact]
	public async Task ApplyAsync_SlowCommit_DoesNotTimeOutAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlConnectionStringBuilder builder = new(await server.CreateDatabaseAsync(cancellationToken)) { CommandTimeout = 1 };
		using DemoFolder folder = new("""
			CREATE TABLE demo.slow (id INTEGER);
			CREATE FUNCTION demo.nap() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_sleep(3); RETURN NULL; END $$;
			CREATE CONSTRAINT TRIGGER nap AFTER INSERT ON demo.slow DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION demo.nap();
			INSERT INTO demo.slow VALUES (1);
			""");

		DeploymentResult result = await new DeploymentRunner(folder.Source, builder.ConnectionString).ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.Equal(2, result.Applied.Count);
	}

	[Fact]
	public async Task ApplyAsync_SessionStateOfAScript_DoesNotReachTheNextOneAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using DemoFolder folder = new(
			"""
			SET search_path = demo;
			SET lock_timeout = '7s';
			SELECT set_config('app.user', 'left behind', false);
			CREATE TEMP TABLE left_behind (id INTEGER);
			GRANT USAGE ON SCHEMA demo TO pg_monitor;
			GRANT INSERT ON demo.history TO pg_monitor;
			SET ROLE pg_monitor;
			""",
			"""
			CREATE TABLE demo.seen AS
			SELECT current_setting('search_path') AS search_path, current_setting('lock_timeout') AS lock_timeout,
				COALESCE(current_setting('app.user', true), '') AS app_user, to_regclass('pg_temp.left_behind') IS NULL AS no_temp,
				current_setting('role') AS role;
			""");

		DeploymentResult result = await new DeploymentRunner(folder.Source, database).ApplyAsync([], cancellationToken);

		Assert.Null(result.Failure);
		Assert.True((bool)(await Sql.RunAsync(
			database,
			"SELECT search_path <> 'demo' AND lock_timeout = '0' AND app_user = '' AND no_temp AND role = 'none' FROM demo.seen",
			cancellationToken))!);
	}

	// Another session holds the lock of the tool longer than the timeouts that the connecting role has.
	[Fact]
	public async Task ApplyAsync_LockHeldByAnotherRun_SaysSoAndWaitsBeyondTheTimeoutsAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		NpgsqlConnectionStringBuilder builder = new(database) { Options = "-c lock_timeout=200ms -c statement_timeout=900ms" };
		using DemoFolder folder = new("CREATE TABLE demo.seen AS SELECT current_setting('lock_timeout') AS l, current_setting('statement_timeout') AS s;");
		// Not pooled: closing a pooled connection keeps its session, and with it the lock.
		NpgsqlConnection holder = new(new NpgsqlConnectionStringBuilder(database) { Pooling = false }.ConnectionString);
		await using (holder.ConfigureAwait(true))
		{
			await holder.OpenAsync(cancellationToken);
			using NpgsqlCommand take = new("SELECT pg_advisory_lock(hashtextextended('goldbull-db', 0))", holder);
			await take.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(true);
			TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
			DeploymentRunner runner = new(folder.Source, builder.ConnectionString) { Waiting = () => waiting.TrySetResult() };

			Task<DeploymentResult> run = runner.ApplyAsync([], cancellationToken);
			Task first = await Task.WhenAny(waiting.Task, run);
			await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
			await holder.CloseAsync().ConfigureAwait(true);
			DeploymentResult result = await run.ConfigureAwait(true);

			Assert.Same(waiting.Task, first);
			Assert.Null(result.Failure);
			Assert.Equal(2, result.Applied.Count);
		}

		Assert.True((bool)(await Sql.RunAsync(database, "SELECT l = '200ms' AND s = '900ms' FROM demo.seen", cancellationToken))!);
	}

	// A missing ';' puts the rest of the connection string, password included, into the name of the database.
	[Theory]
	[InlineData("Database", "3D000")]
	[InlineData("Username", "28P01")]
	public async Task RunAsync_RefusedConnection_DoesNotRepeatTheNameAsync(string keyword, string sqlState)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		NpgsqlConnectionStringBuilder builder = new(await server.CreateDatabaseAsync(cancellationToken));
		builder[keyword] = "nope Password=hidden-4c2a";
		using MemoryStream output = new();
		using MemoryStream error = new();

		int exitCode = await DatabaseApplication.RunAsync(["status"], builder.ConnectionString, output, error, cancellationToken);

		string message = Encoding.UTF8.GetString(error.ToArray());
		Assert.Equal(1, exitCode);
		Assert.Contains(sqlState, message, StringComparison.Ordinal);
		Assert.DoesNotContain("hidden-4c2a", message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("status")]
	[InlineData("plan")]
	[InlineData("apply")]
	public async Task RunAsync_DatabaseNewerThanTheTool_SaysSoAsync(string command)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using DemoFolder newer = new("SELECT 1;");
		await new DeploymentRunner(newer.Source, database).ApplyAsync([], cancellationToken);
		using DemoFolder older = new();
		using MemoryStream output = new();
		using MemoryStream error = new();

		int exitCode = await DatabaseApplication.RunAsync([command, "--path", older.Path], database, output, error, cancellationToken);

		Assert.Equal(0, exitCode);
		Assert.Equal(
			"notice: the schema 'demo' is at version 2, above the last script 1 that this tool has; a newer version of the tool has deployed it.\n",
			Encoding.UTF8.GetString(error.ToArray()));
	}
}
