// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Calls the step queue routines with SQL, without the store, so that each routine that admits or releases a step is
/// pinned on its own.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlLimitRoutineTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStepWithoutALimit_IsClaimedOnce_AndCompletingItRemovesIt()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlDataSource database = fixture.DataSource;
		string hub = $"limit-routines-{Guid.NewGuid():N}";
		await SqlStatements.ExecuteAsync(
			database,
			$"""
			CALL workflow.sp_ensure_partitions();
			CALL workflow.sp_ensure_hub('{hub}');
			CALL workflow.sp_create_workflow('{hub}', 'instance', 'execution', CURRENT_TIMESTAMP, 'Name', '1.0', 'start', NULL, NULL, NULL);
			INSERT INTO workflow.step_messages (hub, instance_id, execution_id, payload) VALUES ('{hub}', 'instance', 'execution', 'step');
			""",
			ct).ConfigureAwait(true);
		string claim = $"SELECT message_id || ' ' || lock_token FROM workflow.fn_claim_step('{hub}', 'worker', INTERVAL '1 minute')";

		string claimed = Assert.Single(await SqlStatements.ReadStringsAsync(database, claim, ct).ConfigureAwait(true));
		Assert.Empty(await SqlStatements.ReadStringsAsync(database, claim, ct).ConfigureAwait(true));

		string[] ids = claimed.Split(' ');
		await SqlStatements.ExecuteAsync(database, $"CALL workflow.sp_complete_step('{hub}', '{ids[0]}', '{ids[1]}', 'instance', 'response')", ct).ConfigureAwait(true);

		Assert.Equal(["0"], await SqlStatements.ReadStringsAsync(database, $"SELECT count(*)::TEXT FROM workflow.step_messages WHERE hub = '{hub}'", ct).ConfigureAwait(true));
	}
}
