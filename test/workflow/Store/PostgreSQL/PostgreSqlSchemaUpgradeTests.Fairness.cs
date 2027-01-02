// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The weighted order script on a database with queued and waiting steps: every step stays as it was, admitted or
/// waiting, and a hub that already had weighted order switched on has its backlog tagged.
/// </summary>
public sealed partial class PostgreSqlSchemaUpgradeTests
{
	private const string FAIRNESS_SLUG = "-fairness.pgsql";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheFairnessScript_KeepsQueuedAndWaitingSteps_AndTagsThoseOfAWeightedHub(bool isWeighted)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		int number = Assert.Single(SchemaScripts.List("workflow"), static script => script.Path.EndsWith(FAIRNESS_SLUG, StringComparison.Ordinal)).Number;
		ScratchDatabase database = await CreatePreviousVersionAsync(role, number, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			// One step of the key a is admitted under the limit, two wait for it; the step of b and the two seeded ones queue.
			await ExecuteAsync(
				database.DataSource,
				$"""
				CALL workflow.sp_set_fairness_settings('{HUB}', {(isWeighted ? "TRUE" : "FALSE")}, 1, NULL);
				CALL workflow.sp_set_limit('{HUB}', 'api', 1, NULL, NULL, NULL);
				CALL workflow.sp_queue_steps('{HUB}', 'seeded', 'execution', ARRAY['limited-1', 'limited-2', 'limited-3'], NULL, ARRAY['api', 'api', 'api'], NULL, NULL, ARRAY['a', 'a', 'a'], NULL);
				CALL workflow.sp_queue_steps('{HUB}', 'seeded', 'execution', ARRAY['plain'], NULL, NULL, NULL, NULL, ARRAY['b'], NULL);
				""",
				ct).ConfigureAwait(true);
			string stepsSql = $"SELECT payload || ' ' || CASE WHEN visible_at = 'infinity' THEN 'waiting' ELSE 'queued' END FROM workflow.step_messages WHERE hub = '{HUB}' ORDER BY 1";
			string[] before = await ReadStringsAsync(database, stepsSql, ct).ConfigureAwait(true);
			Assert.Equal(["limited-1 queued", "limited-2 waiting", "limited-3 waiting", "plain queued", "step-1 queued", "step-2 queued"], before);

			await ApplyScriptAsync(database, number, ct).ConfigureAwait(true);
			await ApplyScriptAsync(database, number, ct).ConfigureAwait(true);

			Assert.Equal(before, await ReadStringsAsync(database, stepsSql, ct).ConfigureAwait(true));
			Assert.Equal(
				[isWeighted ? "6" : "0"],
				await ReadStringsAsync(database, $"SELECT count(*)::TEXT FROM workflow.step_messages WHERE hub = '{HUB}' AND fair_tag IS NOT NULL", ct).ConfigureAwait(true));
			if (isWeighted)
			{
				// A weighted hub needs the lock row of every key that has a step queued, that of the work without a key included.
				Assert.Equal(
					["", "a", "b"],
					await ReadStringsAsync(database, $"SELECT fairness_key FROM workflow.fairness_keys WHERE hub = '{HUB}' ORDER BY 1", ct).ConfigureAwait(true));
			}

			// Every step can still be claimed and completed, those that waited included.
			await ExecuteAsync(
				database.DataSource,
				$$"""
				DO $BODY$
				DECLARE
					v_step RECORD;
					v_changes TEXT[];
				BEGIN
					FOR i IN 1..6 LOOP
						SELECT c.message_id, c.lock_token INTO STRICT v_step
						FROM workflow.fn_claim_step('{{HUB}}', 'worker', INTERVAL '1 minute') AS c;
						CALL workflow.sp_complete_step('{{HUB}}', v_step.message_id, v_step.lock_token, 'seeded', 'response', NULL, v_changes);
					END LOOP;
				END;
				$BODY$;
				""",
				ct).ConfigureAwait(true);
			Assert.Empty(await ReadStringsAsync(database, stepsSql, ct).ConfigureAwait(true));
		}
	}
}
