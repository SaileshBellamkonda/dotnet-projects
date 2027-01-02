// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The scripts of the step limits: every script runs twice on an empty database, and the work queued before the new
/// scripts is still there after them and is claimed. Each test has a database of its own.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlLimitScriptTests(PostgreSqlContainerFixture fixture)
{
	/// <summary>The newest workflow script that knows no step limits.</summary>
	private const int PREVIOUS_VERSION = 10;

	private static readonly string[] _schemas = ["core", "workflow"];

	private static readonly string[] _hubs = ["limits-first", "limits-second"];

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryScript_RunsTwice_OnAnEmptyDatabase()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			foreach (string schema in _schemas)
			{
				foreach ((int number, string path) in SchemaScripts.List(schema))
				{
					await RunFileAsync(database, path, ct).ConfigureAwait(true);
					await RunFileAsync(database, path, ct).ConfigureAwait(true);

					Assert.Equal(
						[number.ToString(CultureInfo.InvariantCulture)],
						await SqlStatements.ReadStringsAsync(database.DataSource, $"SELECT {schema}.get_version()::TEXT", ct).ConfigureAwait(true));
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task QueuedStepsSchedulesAndHubs_OfThePreviousVersion_SurviveTheNewScripts_AndAreClaimed()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			foreach ((_, string path) in SchemaScripts.List("core"))
			{
				await RunFileAsync(database, path, ct).ConfigureAwait(true);
			}

			foreach ((_, string path) in SchemaScripts.List("workflow").Where(static script => script.Number <= PREVIOUS_VERSION))
			{
				await RunFileAsync(database, path, ct).ConfigureAwait(true);
			}

			await SqlStatements.ExecuteAsync(database.DataSource, "CALL workflow.sp_ensure_partitions()", ct).ConfigureAwait(true);
			foreach (string hub in _hubs)
			{
				await SeedAsync(database, hub, ct).ConfigureAwait(true);
			}

			foreach ((_, string path) in SchemaScripts.List("workflow").Where(static script => script.Number > PREVIOUS_VERSION))
			{
				await RunFileAsync(database, path, ct).ConfigureAwait(true);
				await RunFileAsync(database, path, ct).ConfigureAwait(true);
			}

			Assert.Equal(
				_hubs,
				await SqlStatements.ReadStringsAsync(database.DataSource, "SELECT name FROM workflow.hubs WHERE name LIKE 'limits-%' ORDER BY 1", ct).ConfigureAwait(true));
			foreach (string hub in _hubs)
			{
				string claimStep = $"SELECT payload FROM workflow.fn_claim_step('{hub}', 'worker', INTERVAL '1 minute')";
				List<string> steps = [];
				for (int attempt = 0; attempt < 3; attempt++)
				{
					steps.AddRange(await SqlStatements.ReadStringsAsync(database.DataSource, claimStep, ct).ConfigureAwait(true));
				}

				Assert.Equal(["step-1", "step-2"], steps.Order(StringComparer.Ordinal));
				Assert.Equal(
					["schedule"],
					await SqlStatements.ReadStringsAsync(database.DataSource, $"SELECT schedule_id FROM workflow.fn_claim_schedule('{hub}', INTERVAL '1 minute')", ct).ConfigureAwait(true));
			}
		}
	}

	private static async Task RunFileAsync(ScratchDatabase database, string path, CancellationToken cancellationToken)
		=> await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

	/// <summary>Writes a hub with an instance, two queued steps and a schedule that is due.</summary>
	private static Task SeedAsync(ScratchDatabase database, string hub, CancellationToken cancellationToken)
		=> SqlStatements.ExecuteAsync(
			database.DataSource,
			$"""
			CALL workflow.sp_ensure_hub('{hub}');
			CALL workflow.sp_create_workflow('{hub}', 'seeded', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL);
			INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES ('{hub}', 'seeded', 'execution', 'step-1'), ('{hub}', 'seeded', 'execution', 'step-2');
			CALL workflow.sp_create_schedule('{hub}', 'schedule', 'Name', '1.0', 'input', NULL, FALSE, NULL, INTERVAL '1 hour', 'UTC',
				NULL, NULL, 'Skip', INTERVAL '1 day', NULL, CURRENT_TIMESTAMP - INTERVAL '1 minute', NULL);
			""",
			cancellationToken);
}
