// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of what a run reports when it is stopped from outside: by a cancellation or by the loss of its connection.
/// </summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FailureReportingTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>
{
	private const string SLEEP_IN_THE_SCRIPT = " SELECT pg_sleep(30);";

	// The deferred trigger runs inside COMMIT, so the run is stopped while it commits.
	private const string SLEEP_IN_THE_COMMIT = """

		CREATE TABLE extra.slow (id INTEGER);
		CREATE FUNCTION extra.nap() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN PERFORM pg_sleep(30); RETURN NULL; END $$;
		CREATE CONSTRAINT TRIGGER nap AFTER INSERT ON extra.slow DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION extra.nap();
		INSERT INTO extra.slow VALUES (1);
		""";

	[Theory]
	[InlineData(SLEEP_IN_THE_SCRIPT)]
	[InlineData(SLEEP_IN_THE_COMMIT)]
	public async Task ApplyAsync_Cancelled_KeepsWhatWasAppliedAsync(string tail)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(tail);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task<DeploymentResult> run = new DeploymentRunner(folder.Source, database).ApplyAsync([], cancellation.Token);
		await Sql.WaitForSleeperAsync(database, cancellationToken);

		await cancellation.CancelAsync().ConfigureAwait(true);
		DeploymentResult result = await run.ConfigureAwait(true);

		AssertStopped(result);
		Assert.IsAssignableFrom<OperationCanceledException>(result.Failure!.Interruption);
	}

	[Theory]
	[InlineData(SLEEP_IN_THE_SCRIPT)]
	[InlineData(SLEEP_IN_THE_COMMIT)]
	public async Task ApplyAsync_TerminatedBackend_KeepsWhatWasAppliedAndTheErrorAsync(string tail)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(tail);
		Task<DeploymentResult> run = new DeploymentRunner(folder.Source, database).ApplyAsync([], cancellationToken);
		int pid = await Sql.WaitForSleeperAsync(database, cancellationToken);

		await Sql.RunAsync(database, string.Create(CultureInfo.InvariantCulture, $"SELECT pg_terminate_backend({pid})"), cancellationToken);
		DeploymentResult result = await run.ConfigureAwait(true);

		AssertStopped(result);

		// 57P01 is admin_shutdown, what the server says to the terminated session.
		Assert.Equal("57P01", result.Failure!.SqlState);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2025:Do not pass 'IDisposable' instances into unawaited tasks", Justification = "The run is awaited before the streams are disposed.")]
	public async Task RunAsync_Cancelled_PrintsWhatWasAppliedAndExitsWith130Async()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		using BreakFolder folder = new(SLEEP_IN_THE_SCRIPT);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		using MemoryStream output = new();
		using MemoryStream error = new();
		Task<int> run = DatabaseApplication.RunAsync(["apply", "--path", folder.Path], database, output, error, cancellation.Token);
		await Sql.WaitForSleeperAsync(database, cancellationToken);

		await cancellation.CancelAsync().ConfigureAwait(true);

		Assert.Equal(130, await run.ConfigureAwait(true));
		Assert.Equal(
			"applied base/00001-step.pgsql\napplied extra/00001-step.pgsql\n2 scripts applied.\n",
			Encoding.UTF8.GetString(output.ToArray()));
		Assert.Equal(
			"error: extra/00002-step.pgsql: the run stopped (cancelled). The outcome of its transaction is unknown; check with status. "
				+ "Scripts of its transaction: base/00002-step.pgsql, extra/00002-step.pgsql\n",
			Encoding.UTF8.GetString(error.ToArray()));
	}

	[Fact]
	public async Task RunAsync_FailingScript_PrintsNothingOfTheConnectionStringAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string database = await server.CreateDatabaseAsync(cancellationToken);
		NpgsqlConnectionStringBuilder builder = new(database);
		using DemoFolder folder = new("SELECT 1 / 0;");
		using MemoryStream output = new();
		using MemoryStream error = new();

		int exitCode = await DatabaseApplication.RunAsync(["apply", "--path", folder.Path], database, output, error, cancellationToken);

		string printed = Encoding.UTF8.GetString(output.ToArray()) + Encoding.UTF8.GetString(error.ToArray());
		Assert.Equal(1, exitCode);
		Assert.Contains("22012", printed, StringComparison.Ordinal);
		Assert.DoesNotContain("Password", printed, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(builder.Database!, printed, StringComparison.Ordinal);
		Assert.DoesNotContain("Host=", printed, StringComparison.OrdinalIgnoreCase);
	}

	// The group of the break was running: earlier scripts stay reported, and nothing of the group counts as applied.
	private static void AssertStopped(DeploymentResult result)
	{
		Assert.Equal(["base/00001", "extra/00001"], result.Applied.Select(static script => script.Id));
		Assert.NotNull(result.Failure);
		Assert.True(result.Failure.OutcomeUnknown);
		Assert.Equal(["base/00002", "extra/00002"], result.Failure.Group.Select(static script => script.Id));
	}
}
