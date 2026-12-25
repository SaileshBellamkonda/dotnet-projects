// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The step catalogue script on a database with a registered worker: the worker is listed with no steps, and a host that
/// has not been upgraded, which registers with four arguments, keeps working with the grants it already holds.
/// </summary>
public sealed partial class PostgreSqlSchemaUpgradeTests
{
	private const string STEP_CATALOG_SLUG = "-step-catalog.pgsql";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AfterTheStepScript_ARegisteredWorkerListsNoSteps_AndTheFourArgumentRegistrationStillWorks()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		int number = SchemaScripts.List("workflow").Single(static script => script.Path.EndsWith(STEP_CATALOG_SLUG, StringComparison.Ordinal)).Number;
		ScratchDatabase database = await CreatePreviousVersionAsync(role, number, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			// A worker registered on the old schema, and EXECUTE on the two routines the script replaces.
			await ExecuteAsync(
				database.DataSource,
				$$"""
				CALL workflow.sp_register_worker('{{HUB}}', 'before', INTERVAL '1 minute', '[{"Kind":"Workflow","Name":"Order","Version":"V1"}]');
				GRANT EXECUTE ON PROCEDURE workflow.sp_register_worker(TEXT, TEXT, INTERVAL, JSONB) TO {{role}};
				GRANT EXECUTE ON FUNCTION workflow.fn_list_workers(TEXT) TO {{role}};
				""",
				ct).ConfigureAwait(true);

			await ApplyScriptsFromAsync(database, number, ct).ConfigureAwait(true);

			PostgreSqlWorkflowStore store = new(database.DataSource, Options.Create(new PostgreSqlWorkflowStoreOptions { HubName = HUB, EnableListenNotify = false }), NullLogger<PostgreSqlWorkflowStore>.Instance);
			await using (store.ConfigureAwait(true))
			{
				IWorkflowWorkerRegistry registry = store;

				WorkflowWorkerInfo upgraded = Assert.Single((await registry.ListWorkersAsync(ct).ConfigureAwait(true))!);
				Assert.Equal("Order", Assert.Single(upgraded.Definitions).Name);
				Assert.Empty(upgraded.Steps);

				NpgsqlDataSource app = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(database.DataSource.ConnectionString) { Username = role, Password = PASSWORD }.ConnectionString);
				await using (app.ConfigureAwait(true))
				{
					await ExecuteAsync(app, $"CALL workflow.sp_register_worker('{HUB}', 'after', INTERVAL '1 minute', '[]')", ct).ConfigureAwait(true);
					Assert.Equal(
						["after []", "before []"],
						await ReadStringsAsync(app, $"SELECT worker_id || ' ' || steps FROM workflow.fn_list_workers('{HUB}') ORDER BY 1", ct).ConfigureAwait(true));
				}
			}
		}
	}
}
