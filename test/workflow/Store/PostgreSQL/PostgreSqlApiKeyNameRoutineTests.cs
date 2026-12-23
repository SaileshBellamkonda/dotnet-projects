// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Store;

/// <summary>
/// The name patterns of a database API key at the routine level: the column and its checks, the create procedure, the list,
/// and the two validation routines. A restricted key is matched only by the routine that returns the patterns, a key that
/// holds <c>*</c> is matched by both, and a key written before the column existed keeps <c>*</c> through the upgrade.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal of this class or built from its own literals; values are bound parameters.")]
public sealed class PostgreSqlApiKeyNameRoutineTests(PostgreSqlContainerFixture fixture)
{
	private const string INSERT_KEY = """
		INSERT INTO workflow.api_keys (hub_name, name, key_prefix, key_digest, pepper_version, scopes, workflow_names)
		VALUES (@hub, 'name', @prefix, @digest, 1, 'scope', {0})
		""";

	private static readonly CompositeFormat _insertKey = CompositeFormat.Parse(INSERT_KEY);

	/// <summary>Gets the shapes a pattern list may not have, as SQL, with the constraint that refuses each one written directly.</summary>
	/// <value>One row per shape.</value>
	public static TheoryData<string, string> BadShapes => new()
	{
		{ "ARRAY[]::TEXT[]", "chk_api_keys_workflow_names_count" },
		{ "array_fill('n'::TEXT, ARRAY[65])", "chk_api_keys_workflow_names_count" },
		{ "ARRAY[['a'], ['b']]", "chk_api_keys_workflow_names_count" },
		{ "ARRAY['a', NULL]::TEXT[]", "chk_api_keys_workflow_names_null" },
		{ "ARRAY['']", "chk_api_keys_workflow_names_entries" },
		{ "ARRAY['   ']", "chk_api_keys_workflow_names_entries" },
		{ "ARRAY['ok', E'\\t\\n ']", "chk_api_keys_workflow_names_entries" },
		{ "ARRAY[repeat('a', 257)]", "chk_api_keys_workflow_names_entries" },
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheColumn_IsTextArray_NotNull_DefaultsToUnrestricted_AndEveryCheckIsValidated()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		Assert.Equal(
			["text[] NO ARRAY['*'::text]"],
			await ReadStringsAsync("SELECT format_type(a.atttypid, a.atttypmod) || ' ' || CASE WHEN a.attnotnull THEN 'NO' ELSE 'YES' END || ' ' || pg_get_expr(d.adbin, d.adrelid) FROM pg_attribute AS a JOIN pg_attrdef AS d ON d.adrelid = a.attrelid AND d.adnum = a.attnum WHERE a.attrelid = 'workflow.api_keys'::REGCLASS AND a.attname = 'workflow_names'", ct).ConfigureAwait(true));
		Assert.Equal(
			["chk_api_keys_workflow_names_count true", "chk_api_keys_workflow_names_entries true", "chk_api_keys_workflow_names_null true"],
			await ReadStringsAsync("SELECT conname || ' ' || convalidated::TEXT FROM pg_constraint WHERE conrelid = 'workflow.api_keys'::REGCLASS AND conname LIKE 'chk_api_keys_workflow_names%' ORDER BY 1", ct).ConfigureAwait(true));
	}

	[Theory]
	[MemberData(nameof(BadShapes))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ABadList_IsRefusedByTheProcedureAndByTheTable_AndLeavesNoRow(string list, string constraint)
	{
		ArgumentNullException.ThrowIfNull(list);
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();

		PostgresException fromProcedure = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"CALL workflow.sp_create_api_key(@hub, 'name', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, {list})", hub, NewPublicId(), ct)).ConfigureAwait(true);
		Assert.Equal("22023", fromProcedure.SqlState);

		PostgresException fromTable = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync(string.Format(CultureInfo.InvariantCulture, _insertKey, list), hub, "wfk_" + NewPublicId(), ct)).ConfigureAwait(true);
		Assert.Equal("23514", fromTable.SqlState);
		Assert.Equal(constraint, fromTable.ConstraintName);

		Assert.Equal(["0"], await ReadStringsAsync("SELECT count(*)::TEXT FROM workflow.api_keys WHERE hub_name = @hub", ct, hub).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ANullList_IsRefusedByTheProcedureAndByTheTable_AndLeavesNoRow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();

		PostgresException fromProcedure = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'name', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, NULL::TEXT[])", hub, NewPublicId(), ct)).ConfigureAwait(true);
		Assert.Equal("22023", fromProcedure.SqlState);

		PostgresException fromTable = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync(string.Format(CultureInfo.InvariantCulture, _insertKey, "NULL::TEXT[]"), hub, "wfk_" + NewPublicId(), ct)).ConfigureAwait(true);
		Assert.Equal("23502", fromTable.SqlState);

		Assert.Equal(["0"], await ReadStringsAsync("SELECT count(*)::TEXT FROM workflow.api_keys WHERE hub_name = @hub", ct, hub).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheLimitsOfTheListAreAccepted_AtTheirEdge()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();

		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'name', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, array_fill('n'::TEXT, ARRAY[64]))", hub, NewPublicId(), ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'name', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, ARRAY[repeat('a', 256)])", hub, NewPublicId(), ct).ConfigureAwait(true);

		Assert.Equal(["2"], await ReadStringsAsync("SELECT count(*)::TEXT FROM workflow.api_keys WHERE hub_name = @hub", ct, hub).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateAndList_RoundTripThePatterns_AndTheOldPositionalCallMakesAnUnrestrictedKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string restricted = NewPublicId();
		string old = NewPublicId();
		string unnamed = NewPublicId();

		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'restricted', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, ARRAY['Orders/*', 'Billing/Run'])", hub, restricted, ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'old', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL)", hub, old, ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(p_hub_name => @hub, p_name => 'unnamed', p_scopes => 'scope', p_public_id => @publicId, p_key_digest => @digest, p_pepper_version => 1::SMALLINT)", hub, unnamed, ct).ConfigureAwait(true);

		Assert.Equal(
			["old {*}", "restricted {Orders/*,Billing/Run}", "unnamed {*}"],
			await ReadStringsAsync("SELECT name || ' ' || workflow_names::TEXT FROM workflow.fn_list_api_keys(@hub) ORDER BY name", ct, hub).ConfigureAwait(true));

		// The result of the call is still the three INOUT values: id, prefix and creation time.
		Assert.Equal(["3 wfk_" + restricted], await ReadStringsAsync("SELECT count(*)::TEXT || ' ' || max(CASE WHEN name = 'restricted' THEN key_prefix END) FROM workflow.fn_list_api_keys(@hub)", ct, hub).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheReleasedValidation_MatchesOnlyKeysThatHoldAStar_AndTheGrantRoutineMatchesBoth()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string restricted = NewPublicId();
		string unrestricted = NewPublicId();
		string withStar = NewPublicId();
		string legacy = NewPublicId();

		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'restricted', 'scope-r', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, ARRAY['Orders/*'])", hub, restricted, ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'unrestricted', 'scope-u', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL)", hub, unrestricted, ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'withstar', 'scope-s', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, ARRAY['Orders/*', '*'])", hub, withStar, ct).ConfigureAwait(true);

		// A row written the way the first script wrote it, without naming the column.
		await ExecuteAsync("INSERT INTO workflow.api_keys (hub_name, name, key_prefix, key_digest, pepper_version, scopes) VALUES (@hub, 'legacy', 'wfk_' || @publicId, @digest, 1, 'scope-l')", hub, legacy, ct).ConfigureAwait(true);

		Assert.Empty(await ValidateAsync(hub, restricted, ct).ConfigureAwait(true));
		Assert.Equal(["scope-u"], await ValidateAsync(hub, unrestricted, ct).ConfigureAwait(true));
		Assert.Equal(["scope-s"], await ValidateAsync(hub, withStar, ct).ConfigureAwait(true));
		Assert.Equal(["scope-l"], await ValidateAsync(hub, legacy, ct).ConfigureAwait(true));

		Assert.Equal(["scope-r {Orders/*}"], await GrantAsync(hub, restricted, ct).ConfigureAwait(true));
		Assert.Equal(["scope-u {*}"], await GrantAsync(hub, unrestricted, ct).ConfigureAwait(true));
		Assert.Equal(["scope-s {Orders/*,*}"], await GrantAsync(hub, withStar, ct).ConfigureAwait(true));
		Assert.Equal(["scope-l {*}"], await GrantAsync(hub, legacy, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AWrongHub_WrongSecret_WrongPrefix_OrRevokedKey_MatchesOnNeitherRoutine()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string restricted = NewPublicId();
		string unrestricted = NewPublicId();

		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'restricted', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, ARRAY['Orders/*'])", hub, restricted, ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'unrestricted', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL)", hub, unrestricted, ct).ConfigureAwait(true);

		foreach (string id in new[] { restricted, unrestricted })
		{
			Assert.Single(await GrantAsync(hub, id, ct).ConfigureAwait(true));
			Assert.Empty(await GrantAsync(UniqueHub(), id, ct).ConfigureAwait(true));
			Assert.Empty(await GrantAsync(hub, id, ct, secret: "wrong").ConfigureAwait(true));
			Assert.Empty(await GrantAsync(hub, id, ct, prefix: "wfk_" + NewPublicId()).ConfigureAwait(true));
			Assert.Empty(await GrantAsync(hub, id, ct, version: 2).ConfigureAwait(true));
		}

		Assert.Single(await ValidateAsync(hub, unrestricted, ct).ConfigureAwait(true));
		Assert.Empty(await ValidateAsync(UniqueHub(), unrestricted, ct).ConfigureAwait(true));
		Assert.Empty(await ValidateAsync(hub, unrestricted, ct, secret: "wrong").ConfigureAwait(true));
		Assert.Empty(await ValidateAsync(hub, unrestricted, ct, prefix: "wfk_" + NewPublicId()).ConfigureAwait(true));

		string[] keyIds = await ReadStringsAsync("SELECT id::TEXT FROM workflow.api_keys WHERE hub_name = @hub ORDER BY name", ct, hub).ConfigureAwait(true);
		foreach (string keyId in keyIds)
		{
			await ExecuteAsync($"CALL workflow.sp_revoke_api_key(@hub, '{keyId}')", hub, null, ct).ConfigureAwait(true);
		}

		Assert.Empty(await GrantAsync(hub, restricted, ct).ConfigureAwait(true));
		Assert.Empty(await GrantAsync(hub, unrestricted, ct).ConfigureAwait(true));
		Assert.Empty(await ValidateAsync(hub, unrestricted, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheGrantRoutine_RefusesMalformedArrays_AsTheReleasedOneDoes()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		foreach (string routine in new[] { "fn_validate_api_key", "fn_validate_api_key_grant" })
		{
			foreach (string arguments in new[]
			{
				"NULL::SMALLINT[], NULL::BYTEA[]",
				"ARRAY[1::SMALLINT], ARRAY[sha256('a'), sha256('b')]",
				"ARRAY[0::SMALLINT], ARRAY[sha256('a')]",
				"ARRAY[1::SMALLINT], ARRAY['\\x00'::BYTEA]",
				"ARRAY[1::SMALLINT, 1::SMALLINT, 1::SMALLINT, 1::SMALLINT, 1::SMALLINT], ARRAY[sha256('a'), sha256('a'), sha256('a'), sha256('a'), sha256('a')]",
			})
			{
				PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
					() => ExecuteAsync($"SELECT * FROM workflow.{routine}('h', 'wfk_x', {arguments})", "h", null, ct)).ConfigureAwait(true);
				Assert.Equal("22023", exception.SqlState);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task BothValidationRoutines_RecordRowAccessOnAMatchOnly()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string unrestricted = NewPublicId();
		string restricted = NewPublicId();
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'unrestricted', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL)", hub, unrestricted, ct).ConfigureAwait(true);
		await ExecuteAsync("CALL workflow.sp_create_api_key(@hub, 'restricted', 'scope', @publicId, @digest, 1::SMALLINT, NULL, NULL, NULL, ARRAY['Orders/*'])", hub, restricted, ct).ConfigureAwait(true);
		string[] ids = await ReadStringsAsync("SELECT id::TEXT FROM workflow.api_keys WHERE hub_name = @hub ORDER BY name", ct, hub).ConfigureAwait(true);
		const string audited = "SELECT count(*)::TEXT FROM core.audit_table_row_last_accessed WHERE table_schema = 'workflow' AND table_name = 'api_keys' AND primary_key_data->>'id' = @value";

		// Both are misses for the released routine on the restricted key, and for the grant routine with a wrong secret.
		Assert.Empty(await ValidateAsync(hub, restricted, ct).ConfigureAwait(true));
		Assert.Empty(await GrantAsync(hub, restricted, ct, secret: "wrong").ConfigureAwait(true));
		Assert.Equal(["0"], await ReadStringsAsync(audited, ct, ids[0]).ConfigureAwait(true));

		Assert.Single(await GrantAsync(hub, restricted, ct).ConfigureAwait(true));
		Assert.Equal(["1"], await ReadStringsAsync(audited, ct, ids[0]).ConfigureAwait(true));

		Assert.Single(await ValidateAsync(hub, unrestricted, ct).ConfigureAwait(true));
		Assert.Equal(["1"], await ReadStringsAsync(audited, ct, ids[1]).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignatures_AreOnePerRoutine_AndTheReleasedShapesAreKept()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		Assert.Equal(
			[
				"fn_list_api_keys|p_hub_name text|TABLE(id uuid, hub_name text, name text, key_prefix text, scopes text, is_active boolean, created_at timestamp with time zone, updated_at timestamp with time zone, workflow_names text[])",
				"fn_validate_api_key|p_hub_name text, p_key_prefix text, p_pepper_versions smallint[], p_key_digests bytea[]|TABLE(id uuid, scopes text)",
				"fn_validate_api_key_grant|p_hub_name text, p_key_prefix text, p_pepper_versions smallint[], p_key_digests bytea[]|TABLE(id uuid, scopes text, workflow_names text[])",
			],
			await ReadStringsAsync("SELECT p.proname || '|' || pg_get_function_arguments(p.oid) || '|' || pg_get_function_result(p.oid) FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ('fn_list_api_keys', 'fn_validate_api_key', 'fn_validate_api_key_grant') ORDER BY p.proname", ct).ConfigureAwait(true));

		// A procedure lists every argument with its mode; the one new argument is last, an input, and defaults to a star.
		string procedure = Assert.Single(await ReadStringsAsync("SELECT pg_get_function_arguments(p.oid) FROM pg_proc AS p WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname = 'sp_create_api_key'", ct).ConfigureAwait(true));
		Assert.EndsWith("INOUT p_created_at timestamp with time zone DEFAULT NULL::timestamp with time zone, IN p_workflow_names text[] DEFAULT ARRAY['*'::text]", procedure, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheNewRoutines_AreDefinerRoutines_OwnedByTheOwnerRole_AndNotExecutableByPublic()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		string[] rows = await ReadStringsAsync(
			"""
			SELECT p.proname || ' ' || pg_get_userbyid(p.proowner) || ' ' || p.prosecdef::TEXT || ' ' || COALESCE(array_to_string(p.proconfig, ','), '')
				|| ' ' || CASE WHEN EXISTS (SELECT 1 FROM aclexplode(p.proacl) AS a WHERE a.grantee = 0) THEN 'public' ELSE 'no-public' END
			FROM pg_proc AS p
			WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proname IN ('fn_list_api_keys', 'fn_validate_api_key', 'fn_validate_api_key_grant', 'sp_create_api_key')
			ORDER BY 1
			""", ct).ConfigureAwait(true);

		Assert.Equal(4, rows.Length);
		Assert.All(rows, static row => Assert.EndsWith(" goldbull_owner true search_path=workflow, pg_temp no-public", row, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AKeyWrittenBeforeTheColumnExisted_KeepsAStar_AndTheGrantsOfTheListSurvive()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string role = "keys_" + Guid.NewGuid().ToString("N");
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, ct).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			foreach ((_, string path) in SchemaScripts.List("core"))
			{
				await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, ct).ConfigureAwait(true), ct).ConfigureAwait(true);
			}

			foreach ((_, string path) in SchemaScripts.List("workflow").Where(static script => script.Number < NameFiltersNumber))
			{
				await SchemaScripts.RunAsync(database.DataSource, await File.ReadAllTextAsync(path, ct).ConfigureAwait(true), ct).ConfigureAwait(true);
			}

			// A key made the way the released version makes one, a login with grants on the three routines of the key store, then the new script.
			await ExecuteOnAsync(
				database.DataSource,
				$"""
				CALL workflow.sp_create_api_key('hub', 'before', 'scope', 'abcdefgh1234', sha256('before'), 1::SMALLINT, NULL, NULL, NULL);
				CREATE ROLE {role} LOGIN PASSWORD 'keys';
				GRANT USAGE ON SCHEMA workflow TO {role};
				GRANT EXECUTE ON FUNCTION workflow.fn_list_api_keys(TEXT) TO {role} WITH GRANT OPTION;
				GRANT EXECUTE ON FUNCTION workflow.fn_validate_api_key(TEXT, TEXT, SMALLINT[], BYTEA[]) TO {role};
				GRANT EXECUTE ON PROCEDURE workflow.sp_create_api_key(TEXT, TEXT, TEXT, TEXT, BYTEA, SMALLINT, UUID, TEXT, TIMESTAMPTZ) TO {role};
				""",
				ct).ConfigureAwait(true);

			string path3 = SchemaScripts.List("workflow").Single(static script => script.Number == NameFiltersNumber).Path;
			string script = await File.ReadAllTextAsync(path3, ct).ConfigureAwait(true);
			await SchemaScripts.RunAsync(database.DataSource, script, ct).ConfigureAwait(true);
			await SchemaScripts.RunAsync(database.DataSource, script, ct).ConfigureAwait(true);

			Assert.Equal(["before {*}"], await ReadStringsOnAsync(database.DataSource, "SELECT name || ' ' || workflow_names::TEXT FROM workflow.api_keys", ct).ConfigureAwait(true));
			Assert.Equal(["before {*}"], await ReadStringsOnAsync(database.DataSource, "SELECT name || ' ' || workflow_names::TEXT FROM workflow.fn_list_api_keys('hub')", ct).ConfigureAwait(true));
			Assert.Equal(["scope"], await ReadStringsOnAsync(database.DataSource, "SELECT scopes FROM workflow.fn_validate_api_key('hub', 'wfk_abcdefgh1234', ARRAY[1::SMALLINT], ARRAY[sha256('before')])", ct).ConfigureAwait(true));
			Assert.Equal(["scope {*}"], await ReadStringsOnAsync(database.DataSource, "SELECT scopes || ' ' || workflow_names::TEXT FROM workflow.fn_validate_api_key_grant('hub', 'wfk_abcdefgh1234', ARRAY[1::SMALLINT], ARRAY[sha256('before')])", ct).ConfigureAwait(true));

			// The grants the login held on the replaced routines are still there, the grant option included.
			Assert.Equal(
				["fn_list_api_keys true", "fn_validate_api_key false", "fn_validate_api_key_grant false", "sp_create_api_key false"],
				await ReadStringsOnAsync(database.DataSource, $"SELECT p.proname || ' ' || a.is_grantable::TEXT FROM pg_proc AS p CROSS JOIN LATERAL aclexplode(p.proacl) AS a JOIN pg_roles AS r ON r.oid = a.grantee WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND r.rolname = '{role}' AND a.privilege_type = 'EXECUTE' ORDER BY 1", ct).ConfigureAwait(true));

			// Every constraint holds and none is left half-checked.
			Assert.Equal(
				["chk_api_keys_workflow_names_count true", "chk_api_keys_workflow_names_entries true", "chk_api_keys_workflow_names_null true"],
				await ReadStringsOnAsync(database.DataSource, "SELECT conname || ' ' || convalidated::TEXT FROM pg_constraint WHERE conrelid = 'workflow.api_keys'::REGCLASS AND conname LIKE 'chk_api_keys_workflow_names%' ORDER BY 1", ct).ConfigureAwait(true));
		}
	}

	private static int NameFiltersNumber => SchemaScripts.List("workflow").Single(static script => script.Path.EndsWith("-workflow-name-filters.pgsql", StringComparison.Ordinal)).Number;

	private static string UniqueHub() => "key-names-" + Guid.NewGuid().ToString("N");

	/// <summary>Makes 12 characters of a-z and 0-9, a public id; the digest of a key is taken from it, so it also tells keys apart.</summary>
	private static string NewPublicId() => Guid.NewGuid().ToString("N")[..12];

	private static byte[] DigestOf(string publicId, string secret = "secret") => SHA256.HashData(Encoding.UTF8.GetBytes(publicId + "|" + secret));

	/// <summary>Runs a statement that names <c>@hub</c>, <c>@publicId</c> and <c>@digest</c>; the digest is the one <see cref="ValidateAsync"/> presents for that public id.</summary>
	private async Task ExecuteAsync(string sql, string hub, string? publicId, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", hub);
			if (publicId is not null)
			{
				string id = publicId.StartsWith("wfk_", StringComparison.Ordinal) ? publicId[4..] : publicId;
				_ = command.Parameters.AddWithValue("publicId", id);
				_ = command.Parameters.AddWithValue("prefix", "wfk_" + id);
				_ = command.Parameters.AddWithValue("digest", NpgsqlDbType.Bytea, DigestOf(id));
			}
			else
			{
				_ = command.Parameters.AddWithValue("digest", NpgsqlDbType.Bytea, DigestOf("none"));
				_ = command.Parameters.AddWithValue("publicId", "abcdefghijkl");
				_ = command.Parameters.AddWithValue("prefix", "wfk_abcdefghijkl");
			}

			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private Task<string[]> ValidateAsync(string hub, string publicId, CancellationToken cancellationToken, string secret = "secret", string? prefix = null, short version = 1)
		=> RunValidationAsync("SELECT scopes FROM workflow.fn_validate_api_key(@hub, @prefix, @versions, @digests)", hub, publicId, secret, prefix, version, cancellationToken);

	private Task<string[]> GrantAsync(string hub, string publicId, CancellationToken cancellationToken, string secret = "secret", string? prefix = null, short version = 1)
		=> RunValidationAsync("SELECT scopes || ' ' || workflow_names::TEXT FROM workflow.fn_validate_api_key_grant(@hub, @prefix, @versions, @digests)", hub, publicId, secret, prefix, version, cancellationToken);

	private async Task<string[]> RunValidationAsync(string sql, string hub, string publicId, string secret, string? prefix, short version, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = command.Parameters.AddWithValue("hub", hub);
			_ = command.Parameters.AddWithValue("prefix", prefix ?? "wfk_" + publicId);
			_ = command.Parameters.AddWithValue("versions", NpgsqlDbType.Array | NpgsqlDbType.Smallint, new[] { version });
			_ = command.Parameters.AddWithValue("digests", NpgsqlDbType.Array | NpgsqlDbType.Bytea, new[] { DigestOf(publicId, secret) });
			return await ReadAsync(command, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<string[]> ReadStringsAsync(string sql, CancellationToken cancellationToken, string? value = null)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			if (value is not null)
			{
				_ = command.Parameters.AddWithValue("hub", value);
				_ = command.Parameters.AddWithValue("value", value);
			}

			return await ReadAsync(command, cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<string[]> ReadStringsOnAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			return await ReadAsync(command, cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task ExecuteOnAsync(NpgsqlDataSource dataSource, string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = dataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private static async Task<string[]> ReadAsync(NpgsqlCommand command, CancellationToken cancellationToken)
	{
		List<string> rows = [];
		NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
		await using (reader.ConfigureAwait(false))
		{
			while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
			{
				rows.Add(reader.GetValue(0).ToString() ?? string.Empty);
			}
		}

		return [.. rows];
	}
}
