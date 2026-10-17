// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves that no <c>SECURITY DEFINER</c> routine of the <c>CORE</c> and <c>WORKFLOW</c> schemas is executable by
/// <c>PUBLIC</c>: a freshly-provisioned database lets only the owner call them until the deployer grants the
/// application role. It also proves that the owner role, <c>goldbull_owner</c>, owns the <c>CORE</c> and
/// <c>WORKFLOW</c> schemas, their tables and their routines, that it can itself call a definer routine, and that a role
/// with the grants the setup guide gives the application can use the routines, except for revoking an API key, which
/// takes the guide's key admin role. Both roles are made from the guide's own statements.
/// </summary>
/// <remarks>
/// A routine is executable by <c>PUBLIC</c> the moment it is created, and a <c>SECURITY DEFINER</c> routine runs with
/// its owner's rights, so without a revoke any role that can reach the schema could call it (for example the audit
/// writer <c>CORE.SP_RECORD_ROW_ACCESS_SET</c>). The probe role gets <c>USAGE</c> on both schemas so a refusal can only
/// come from the missing <c>EXECUTE</c> privilege, never from the schema.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is fixed text or uses a parameter; the role name is a constant.")]
public sealed class SecurityDefinerPrivilegeTests(PostgreSqlContainerFixture fixture)
{
	private const string PROBE_ROLE = "security_definer_probe";
	private const string INSUFFICIENT_PRIVILEGE = "42501";
	private const string OWNER_ROLE = "goldbull_owner";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NoSecurityDefinerRoutine_IsExecutableByPublic()
	{
		await EnsureProbeRoleAsync();

		const string sql = """
			SELECT P.OID::REGPROCEDURE::TEXT
			FROM PG_CATALOG.PG_PROC P
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = P.PRONAMESPACE
			WHERE P.PROSECDEF
				AND N.NSPNAME IN ('core', 'workflow')
				AND HAS_FUNCTION_PRIVILEGE(@role, P.OID, 'EXECUTE')
			ORDER BY 1
			""";

		List<string> executable = await QueryTextsAsync(sql, ("role", PROBE_ROLE));

		Assert.True(await CountSecurityDefinerRoutinesAsync() > 0, "The schemas must contain SECURITY DEFINER routines, or this test proves nothing.");
		Assert.True(executable.Count == 0, "SECURITY DEFINER routines executable by PUBLIC: " + string.Join(", ", executable));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NonOwnerRole_IsRefused_WhenCallingASecurityDefinerProcedure()
	{
		await EnsureProbeRoleAsync();

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsRoleAsync(PROBE_ROLE, "CALL CORE.SP_RECORD_ROW_ACCESS_SET('core', 'probe_refused', ARRAY['{\"id\": \"1\"}']::JSONB[])"));

		Assert.Equal(INSUFFICIENT_PRIVILEGE, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task NonOwnerRole_IsRefused_WhenCallingASecurityDefinerFunction()
	{
		await EnsureProbeRoleAsync();

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsRoleAsync(PROBE_ROLE, "SELECT * FROM CORE.FN_GET_APPLICATION_INTERNAL(ARRAY[]::UUID[])"));

		Assert.Equal(INSUFFICIENT_PRIVILEGE, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Owner_CanStillCallASecurityDefinerProcedure()
	{
		string tableName = "probe_owner_" + Guid.NewGuid().ToString("N");

		await ExecuteAsRoleAsync(OWNER_ROLE, $"CALL CORE.SP_RECORD_ROW_ACCESS_SET('core', '{tableName}', ARRAY['{{\"id\": \"1\"}}']::JSONB[])");

		List<string> rows = await QueryTextsAsync(
			"SELECT TABLE_NAME FROM CORE.AUDIT_TABLE_ROW_LAST_ACCESSED WHERE TABLE_NAME = @name",
			("name", tableName));

		Assert.Single(rows);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EveryCoreAndWorkflowObject_IsOwnedByTheOwnerRole()
	{
		const string sql = """
			SELECT 'schema ' || N.NSPNAME
			FROM PG_CATALOG.PG_NAMESPACE N
			WHERE N.NSPNAME IN ('core', 'workflow') AND PG_GET_USERBYID(N.NSPOWNER) <> @owner
			UNION ALL
			SELECT 'table ' || C.OID::REGCLASS::TEXT
			FROM PG_CATALOG.PG_CLASS C
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = C.RELNAMESPACE
			WHERE N.NSPNAME IN ('core', 'workflow') AND C.RELKIND IN ('r', 'p', 'S', 'v', 'm') AND NOT C.RELISPARTITION AND PG_GET_USERBYID(C.RELOWNER) <> @owner
			UNION ALL
			SELECT 'routine ' || P.OID::REGPROCEDURE::TEXT
			FROM PG_CATALOG.PG_PROC P
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = P.PRONAMESPACE
			WHERE N.NSPNAME IN ('core', 'workflow') AND PG_GET_USERBYID(P.PROOWNER) <> @owner
			ORDER BY 1
			""";

		List<string> foreign = await QueryTextsAsync(sql, ("owner", OWNER_ROLE));

		Assert.True(foreign.Count == 0, "Objects not owned by the owner role: " + string.Join(", ", foreign));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMonthPartitionTheProcedureCreates_IsOwnedByTheOwnerRole()
	{
		// Far enough ahead that it is certainly missing, and rolled back so that it stays missing for every other test.
		List<string> owners = await QueryTextsAsync(
			"""
			BEGIN;
			CALL workflow.sp_ensure_partitions(0, 120);
			SELECT pg_get_userbyid(relowner)
			FROM pg_class
			WHERE oid = to_regclass('workflow.executions_' || to_char((CURRENT_TIMESTAMP AT TIME ZONE 'UTC') + INTERVAL '120 months', 'YYYY_MM'));
			ROLLBACK;
			""").ConfigureAwait(true);

		Assert.Equal([OWNER_ROLE], owners);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARoleWithTheGrantsOfTheSetupGuide_CanWriteAndReadThroughTheRoutines_AndHasNoTableAccess()
	{
		string role = (await CreateDocumentedRolesAsync().ConfigureAwait(true)).Application;
		string hub = "grants-" + Guid.NewGuid().ToString("N");

		// A write that reaches tables, an extension function and the row-access writer of another schema.
		await ExecuteAsRoleAsync(role, $"""
			CALL workflow.sp_ensure_partitions();
			CALL workflow.sp_ensure_hub('{hub}');
			CALL workflow.sp_create_api_key('{hub}', 'name', 'scope', left(md5('{hub}'), 12), sha256('{hub}'), 1::SMALLINT, NULL, NULL, NULL);
			SELECT count(*) FROM workflow.fn_validate_api_key('{hub}', 'wfk_' || left(md5('{hub}'), 12), ARRAY[1::SMALLINT], ARRAY[sha256('{hub}')]);
			SELECT count(*) FROM workflow.fn_list_api_keys('{hub}');
			SELECT count(*) FROM workflow.fn_query_entities('{hub}');
			""").ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsRoleAsync(role, "SELECT count(*) FROM workflow.instances")).ConfigureAwait(true);
		Assert.Equal(INSUFFICIENT_PRIVILEGE, exception.SqlState);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApplicationRoleOfTheSetupGuide_CanUseKeysButNotRevokeThem_AndTheKeyAdminRoleCan()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		(string application, string keyAdmin) = await CreateDocumentedRolesAsync().ConfigureAwait(true);
		string hub = "key-roles-" + Guid.NewGuid().ToString("N");

		NpgsqlDataSource applicationSource = DataSourceAs(application);
		await using (applicationSource.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore asApplication = ApiKeyStoreTestPlatform.CreateStore(applicationSource);
			ApiKeyCreated created = await asApplication.CreateKeyAsync(hub, "name", "scope", ct).ConfigureAwait(true);
			Assert.Equal("scope", await asApplication.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
			Assert.Equal(created.Id, Assert.Single(await asApplication.ListKeysAsync(hub, ct).ConfigureAwait(true)).Id);

			WorkflowStoreConfigurationException refused = await Assert.ThrowsAsync<WorkflowStoreConfigurationException>(
				() => asApplication.RevokeKeyAsync(hub, created.Id, ct)).ConfigureAwait(true);
			Assert.Equal(INSUFFICIENT_PRIVILEGE, refused.ProviderErrorCode);
			Assert.Equal("scope", await asApplication.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));

			NpgsqlDataSource keyAdminSource = DataSourceAs(keyAdmin);
			await using (keyAdminSource.ConfigureAwait(true))
			{
				PostgreSqlApiKeyStore asKeyAdmin = ApiKeyStoreTestPlatform.CreateStore(keyAdminSource);
				ApiKeyCreated second = await asKeyAdmin.CreateKeyAsync(hub, "second", "scope", ct).ConfigureAwait(true);
				Assert.Equal("scope", await asKeyAdmin.ValidateKeyAsync(hub, second.RawKey, ct).ConfigureAwait(true));
				Assert.Equal(2, (await asKeyAdmin.ListKeysAsync(hub, ct).ConfigureAwait(true)).Count);

				await asKeyAdmin.RevokeKeyAsync(hub, created.Id, ct).ConfigureAwait(true);

				Assert.Null(await asApplication.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
			}
		}
	}

	/// <summary>
	/// Creates an application role and a key admin role of this run with the statements of the setup guide, read from the
	/// guide itself, with only the two role names replaced.
	/// </summary>
	private async Task<(string Application, string KeyAdmin)> CreateDocumentedRolesAsync()
	{
		string suffix = Guid.NewGuid().ToString("N");
		string application = "app_" + suffix;
		string keyAdmin = "key_admin_" + suffix;
		string guide = await File.ReadAllTextAsync(
			Path.Combine(PostgreSqlContainerFixture.FindRepositoryRoot(), "docs", "guide", "database-setup.md"),
			TestContext.Current.CancellationToken).ConfigureAwait(false);

		await ExecuteAsRoleAsync(null, $"CREATE ROLE {application} NOLOGIN;").ConfigureAwait(false);
		foreach (string heading in (string[])["## Routine privileges", "### Workflow API key admin role"])
		{
			string statements = FirstSqlBlockAfter(guide, heading)
				.Replace("workflow_key_admin", keyAdmin, StringComparison.Ordinal)
				.Replace("app_role", application, StringComparison.Ordinal);
			await ExecuteAsRoleAsync(null, statements).ConfigureAwait(false);
		}

		return (application, keyAdmin);
	}

	private static string FirstSqlBlockAfter(string markdown, string heading)
	{
		const string OPENING = "```sql";
		int section = markdown.IndexOf('\n' + heading, StringComparison.Ordinal);
		Assert.True(section >= 0, $"The setup guide has no heading '{heading}'.");
		int start = markdown.IndexOf(OPENING, section, StringComparison.Ordinal);
		Assert.True(start >= 0, $"The setup guide has no SQL after '{heading}'.");
		start += OPENING.Length;
		return markdown[start..markdown.IndexOf("```", start, StringComparison.Ordinal)];
	}

	/// <summary>Opens a data source whose sessions run as the given role from their start.</summary>
	private NpgsqlDataSource DataSourceAs(string role)
		=> NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Options = $"-c role={role}" }.ConnectionString);

	/// <summary>Creates the unprivileged probe role (idempotent) and lets it see both schemas.</summary>
	private async Task EnsureProbeRoleAsync()
	{
		const string sql = $$"""
			DO $BODY$
			BEGIN
				IF NOT EXISTS (SELECT 1 FROM PG_CATALOG.PG_ROLES WHERE ROLNAME = '{{PROBE_ROLE}}') THEN
					CREATE ROLE {{PROBE_ROLE}} NOLOGIN;
				END IF;
			END;
			$BODY$;
			GRANT USAGE ON SCHEMA CORE, WORKFLOW TO {{PROBE_ROLE}};
			""";

		await ExecuteAsRoleAsync(null, sql).ConfigureAwait(false);
	}

	private async Task<long> CountSecurityDefinerRoutinesAsync()
	{
		List<string> counts = await QueryTextsAsync(
			"""
			SELECT COUNT(*)::TEXT
			FROM PG_CATALOG.PG_PROC P
			JOIN PG_CATALOG.PG_NAMESPACE N ON N.OID = P.PRONAMESPACE
			WHERE P.PROSECDEF AND N.NSPNAME IN ('core', 'workflow')
			""").ConfigureAwait(false);

		return long.Parse(counts[0], System.Globalization.CultureInfo.InvariantCulture);
	}

	/// <summary>Runs one statement on a fresh connection, optionally after <c>SET ROLE</c> to the given role.</summary>
	private async Task ExecuteAsRoleAsync(string? role, string sql)
	{
		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			if (role is not null)
			{
				NpgsqlCommand setRole = new($"SET ROLE {role}", connection);
				await using (setRole.ConfigureAwait(false))
				{
					await setRole.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				}
			}

			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			}
		}
	}

	private async Task<List<string>> QueryTextsAsync(string sql, params (string Name, string Value)[] parameters)
	{
		List<string> texts = [];

		NpgsqlConnection connection = fixture.DataSource.CreateConnection();
		await using (connection.ConfigureAwait(false))
		{
			await connection.OpenAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			NpgsqlCommand command = new(sql, connection);
			await using (command.ConfigureAwait(false))
			{
				foreach ((string name, string value) in parameters)
				{
					command.Parameters.AddWithValue(name, value);
				}

				NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
				await using (reader.ConfigureAwait(false))
				{
					while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
					{
						texts.Add(reader.GetString(0));
					}
				}
			}
		}

		return texts;
	}
}
