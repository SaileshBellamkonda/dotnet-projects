// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The relay name script replaces the name matcher alone: a restricted list stops allowing the event relay, everything
/// else it answered stays, and the function keeps its owner and the grants a deployer gave it.
/// </summary>
public sealed partial class PostgreSqlSchemaUpgradeTests
{
	private const string RELAY_NAME_SLUG = "-event-relay-name.pgsql";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRelayNameScript_RefusesTheRelayToARestrictedList_AndKeepsOwnerAndGrants()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "upgrade_" + Guid.NewGuid().ToString("N");
		int number = SchemaScripts.List("workflow").Single(static script => script.Path.EndsWith(RELAY_NAME_SLUG, StringComparison.Ordinal)).Number;
		string answers = """
			SELECT name || ' ' || workflow.fn_name_allowed(ARRAY['Workflow/*', 'Order'], name)::TEXT || ' ' || workflow.fn_name_allowed(ARRAY['*'], name)::TEXT
			FROM unnest(ARRAY['Order', 'Workflow/EntityCall', 'Workflow/EventRelay', 'Workflow/eventrelay']) AS t(name)
			ORDER BY 1
			""";
		string grants = "SELECT pg_get_userbyid(p.proowner) || ' ' || a.grantee::REGROLE::TEXT || ' ' || a.privilege_type || ' ' || a.is_grantable::TEXT FROM pg_proc AS p CROSS JOIN LATERAL aclexplode(p.proacl) AS a WHERE p.oid = 'workflow.fn_name_allowed(text[], text)'::REGPROCEDURE ORDER BY 1";
		ScratchDatabase database = await CreatePreviousVersionAsync(role, number, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await ExecuteAsync(database.DataSource, $"GRANT EXECUTE ON FUNCTION workflow.fn_name_allowed(TEXT[], TEXT) TO {role} WITH GRANT OPTION", ct).ConfigureAwait(true);
			string[] grantsBefore = await ReadStringsAsync(database, grants, ct).ConfigureAwait(true);
			Assert.Contains($"goldbull_owner {role} EXECUTE true", grantsBefore);
			Assert.Contains("Workflow/EventRelay true true", await ReadStringsAsync(database, answers, ct).ConfigureAwait(true));

			await ApplyScriptAsync(database, number, ct).ConfigureAwait(true);
			await ApplyScriptAsync(database, number, ct).ConfigureAwait(true);

			string[] answered = await ReadStringsAsync(database, answers, ct).ConfigureAwait(true);
			Assert.Equal(
				["Order true true", "Workflow/EntityCall false true", "Workflow/EventRelay false true", "Workflow/eventrelay true true"],
				answered.Order(StringComparer.Ordinal));
			Assert.Equal(grantsBefore, await ReadStringsAsync(database, grants, ct).ConfigureAwait(true));
		}
	}
}
