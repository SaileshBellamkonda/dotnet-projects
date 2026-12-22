// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <see cref="PostgreSqlApiKeyStore"/> as an <see cref="IWorkflowNamedApiKeyStore"/> against a real PostgreSQL container:
/// a key is created with workflow name patterns or, without them, with <c>*</c>; a bad list is refused before anything is
/// written; the create response, the list and the validation all carry the patterns that were stored; and a key limited to
/// names can be validated only through the grant, never as an unrestricted key.
/// </summary>
/// <remarks>
/// Every case that reads a list back compares it with a list that is not <c>["*"]</c>, because the key records default to that
/// list and a store that forgot to fill it would otherwise look correct.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlApiKeyNameStoreTests(PostgreSqlContainerFixture fixture)
{
	private const string SCOPES = "workflow.workflows.read";

	private const string OTHER_PEPPER = "ZmVkY2JhOTg3NjU0MzIxMGZlZGNiYTk4NzY1NDMyMTA=";

	private PostgreSqlApiKeyStore Store => ApiKeyStoreTestPlatform.CreateStore(fixture.DataSource);

	[Fact]
	public async Task CreateKey_WithoutPatterns_WritesTheStarPattern()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();

		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "plain", SCOPES, ct).ConfigureAwait(true);

		Assert.Equal(["*"], created.WorkflowNames);
		Assert.Equal(["*"], Assert.Single(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true)).WorkflowNames);
		Assert.Equal(["*"], Assert.Single(await ReadStoredNamesAsync(hub, ct).ConfigureAwait(true)));
	}

	[Fact]
	public async Task CreateKey_WithPatterns_StoresThemAsGiven_AndTheResponseListAndGrantCarryThem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string[] names = ["Orders/*", "Billing run", " padded ", "100%_\\"];

		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "restricted", SCOPES, names, ct).ConfigureAwait(true);

		// Patterns are literal text: nothing is trimmed, reordered or escaped on the way in.
		Assert.Equal(names, created.WorkflowNames);
		Assert.Equal(names, Assert.Single(await ReadStoredNamesAsync(hub, ct).ConfigureAwait(true)));
		Assert.Equal(names, Assert.Single(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true)).WorkflowNames);

		ApiKeyGrant? grant = await Store.ValidateKeyGrantAsync(hub, created.RawKey, ct).ConfigureAwait(true);
		Assert.NotNull(grant);
		Assert.Equal(SCOPES, grant.Scopes);
		Assert.Equal(names, grant.WorkflowNames);
	}

	[Fact]
	public async Task ValidateKey_ARestrictedKey_IsNeverMatchedAsAnUnrestrictedOne()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated restricted = await Store.CreateKeyAsync(hub, "restricted", SCOPES, ["Orders/*"], ct).ConfigureAwait(true);
		ApiKeyCreated withStar = await Store.CreateKeyAsync(hub, "with-star", "workflow.workflows.list", ["Orders/*", "*"], ct).ConfigureAwait(true);

		// The released call returns scopes alone, so it must not authenticate a key that has a restriction.
		Assert.Null(await Store.ValidateKeyAsync(hub, restricted.RawKey, ct).ConfigureAwait(true));
		Assert.Equal("workflow.workflows.list", await Store.ValidateKeyAsync(hub, withStar.RawKey, ct).ConfigureAwait(true));
		Assert.Equal(["Orders/*", "*"], (await Store.ValidateKeyGrantAsync(hub, withStar.RawKey, ct).ConfigureAwait(true))!.WorkflowNames);
	}

	[Fact]
	public async Task ValidateKeyGrant_KeepsTheHubScopeAndRejectsAWrongKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "restricted", SCOPES, ["Orders/*"], ct).ConfigureAwait(true);

		Assert.Null(await Store.ValidateKeyGrantAsync(UniqueHub(), created.RawKey, ct).ConfigureAwait(true));
		Assert.Null(await Store.ValidateKeyGrantAsync(hub, "wfk_not-the-real-key-value-1234", ct).ConfigureAwait(true));
		Assert.Null(await Store.ValidateKeyGrantAsync(hub, created.RawKey + "x", ct).ConfigureAwait(true));
	}

	[Fact]
	public async Task Revoke_ARestrictedKey_StopsItsGrant()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "restricted", SCOPES, ["Orders/*"], ct).ConfigureAwait(true);
		Assert.NotNull(await Store.ValidateKeyGrantAsync(hub, created.RawKey, ct).ConfigureAwait(true));

		await Store.RevokeKeyAsync(hub, created.Id, ct).ConfigureAwait(true);

		Assert.Null(await Store.ValidateKeyGrantAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		Assert.Empty(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true));
	}

	[Fact]
	public async Task ValidateKeyGrant_AKeyIssuedUnderAnAcceptedPepper_Validates_AndStopsWhenThatPepperIsRemoved()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "old-pepper", SCOPES, ["Orders/*"], ct).ConfigureAwait(true);
		PostgreSqlApiKeyStore rotated = ApiKeyStoreTestPlatform.CreateStore(
			fixture.DataSource,
			new PostgreSqlApiKeyStoreOptions
			{
				Pepper = OTHER_PEPPER,
				PepperVersion = 2,
				AcceptedPeppers = [new PostgreSqlApiKeyStorePepper { Version = 1, Value = ApiKeyStoreTestPlatform.TEST_PEPPER }],
			});

		ApiKeyCreated reissued = await rotated.CreateKeyAsync(hub, "new-pepper", SCOPES, ["Billing/*"], ct).ConfigureAwait(true);

		Assert.Equal(["Orders/*"], (await rotated.ValidateKeyGrantAsync(hub, created.RawKey, ct).ConfigureAwait(true))!.WorkflowNames);
		Assert.Equal(["Billing/*"], (await rotated.ValidateKeyGrantAsync(hub, reissued.RawKey, ct).ConfigureAwait(true))!.WorkflowNames);

		PostgreSqlApiKeyStore retired = ApiKeyStoreTestPlatform.CreateStore(
			fixture.DataSource,
			new PostgreSqlApiKeyStoreOptions { Pepper = OTHER_PEPPER, PepperVersion = 2 });

		Assert.Null(await retired.ValidateKeyGrantAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		Assert.NotNull(await retired.ValidateKeyGrantAsync(hub, reissued.RawKey, ct).ConfigureAwait(true));
	}

	[Fact]
	public async Task AKeyWrittenBeforeTheColumnExisted_ValidatesAsUnrestricted_ThroughBothCalls()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string publicId = Guid.NewGuid().ToString("N")[..12];
		string rawKey = $"wfk_{publicId}_{new string('A', 43)}";
		byte[] mac = HMACSHA3_256.HashData(Convert.FromBase64String(ApiKeyStoreTestPlatform.TEST_PEPPER), (byte[])[.. Encoding.UTF8.GetBytes(hub), 0, .. Encoding.ASCII.GetBytes(rawKey)]);

		// A row as the first script wrote it, without the column: what a key issued before the upgrade holds afterwards.
		NpgsqlCommand insert = fixture.DataSource.CreateCommand("INSERT INTO workflow.api_keys (hub_name, name, key_prefix, key_digest, pepper_version, scopes) VALUES (@hub, 'legacy', @prefix, @digest, 1, @scopes)");
		await using (insert.ConfigureAwait(true))
		{
			_ = insert.Parameters.AddWithValue("hub", hub);
			_ = insert.Parameters.AddWithValue("prefix", "wfk_" + publicId);
			_ = insert.Parameters.AddWithValue("digest", NpgsqlTypes.NpgsqlDbType.Bytea, mac);
			_ = insert.Parameters.AddWithValue("scopes", SCOPES);
			Assert.Equal(1, await insert.ExecuteNonQueryAsync(ct).ConfigureAwait(true));
		}

		Assert.Equal(SCOPES, await Store.ValidateKeyAsync(hub, rawKey, ct).ConfigureAwait(true));
		Assert.Equal(["*"], (await Store.ValidateKeyGrantAsync(hub, rawKey, ct).ConfigureAwait(true))!.WorkflowNames);
		Assert.Equal(["*"], Assert.Single(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true)).WorkflowNames);
	}

	/// <summary>Gets the lists a store must refuse before it writes anything.</summary>
	/// <value>A name for each list.</value>
	public static TheoryData<string> BadLists =>
	[
		"empty",
		"one blank entry",
		"one whitespace entry",
		"a blank entry after a good one",
		"a null entry",
		"too many entries",
		"an entry that is too long",
		"an entry of too many code points",
	];

	[Theory]
	[MemberData(nameof(BadLists))]
	public async Task CreateKey_WithAnUnusableList_ThrowsAndWritesNothing(string which)
	{
		ArgumentNullException.ThrowIfNull(which);
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string[] names = BadList(which);

		await Assert.ThrowsAsync<ArgumentException>(() => Store.CreateKeyAsync(hub, "bad", SCOPES, names, ct)).ConfigureAwait(true);

		Assert.Empty(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true));
		Assert.Empty(await ReadStoredNamesAsync(hub, ct).ConfigureAwait(true));
	}

	// The list is judged before any connection is opened: a store that cannot reach a database still refuses it as a bad argument,
	// which shows the check is the store's own and not only the database's backstop.
	[Theory]
	[MemberData(nameof(BadLists))]
	public async Task CreateKey_WithAnUnusableList_IsRefusedBeforeTheDatabaseIsCalled(string which)
	{
		ArgumentNullException.ThrowIfNull(which);
		string[] names = BadList(which);
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Timeout=2;Username=nobody;Password=nobody");
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);

			await Assert.ThrowsAsync<ArgumentException>(() => store.CreateKeyAsync("hub", "bad", SCOPES, names, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task CreateKey_ANullList_ThrowsAndWritesNothing()
	{
		string hub = UniqueHub();

		await Assert.ThrowsAsync<ArgumentNullException>(() => Store.CreateKeyAsync(hub, "bad", SCOPES, null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(await Store.ListKeysAsync(hub, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	// The limits of the store are the limits of the database checks: the edge values are accepted by both, one more is refused by both,
	// and the length counts code points as the database does, so a surrogate pair is one.
	[Fact]
	public async Task TheBounds_AreTheBoundsOfTheDatabaseChecks()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string[] atLimit = [.. Enumerable.Range(0, PostgreSqlApiKeyStore.MAXIMUM_WORKFLOW_NAMES).Select(static index => $"n{index}")];
		string longest = new('a', PostgreSqlApiKeyStore.MAXIMUM_WORKFLOW_NAME_LENGTH);
		string longestPairs = string.Concat(Enumerable.Repeat("\U0001F600", PostgreSqlApiKeyStore.MAXIMUM_WORKFLOW_NAME_LENGTH));

		await Store.CreateKeyAsync(hub, "most", SCOPES, atLimit, ct).ConfigureAwait(true);
		await Store.CreateKeyAsync(hub, "longest", SCOPES, [longest], ct).ConfigureAwait(true);
		await Store.CreateKeyAsync(hub, "longest-pairs", SCOPES, [longestPairs], ct).ConfigureAwait(true);

		// The database, called directly with the first value over each limit, refuses it too.
		foreach (string over in new[] { "array_fill('n'::TEXT, ARRAY[65])", "ARRAY[repeat('a', 257)]", "ARRAY[repeat(chr(128512), 257)]" })
		{
			NpgsqlCommand create = fixture.DataSource.CreateCommand(
				$"CALL workflow.sp_create_api_key(@hub, 'over', 'scope', @public_id, @digest, 1::SMALLINT, NULL, NULL, NULL, {over})");
			await using (create.ConfigureAwait(true))
			{
				_ = create.Parameters.AddWithValue("hub", hub);
				_ = create.Parameters.AddWithValue("public_id", Guid.NewGuid().ToString("N")[..12]);
				_ = create.Parameters.AddWithValue("digest", NpgsqlTypes.NpgsqlDbType.Bytea, new byte[32]);
				PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => create.ExecuteNonQueryAsync(ct)).ConfigureAwait(true);
				Assert.Equal("22023", refused.SqlState);
			}
		}

		Assert.Equal(3, (await Store.ListKeysAsync(hub, ct).ConfigureAwait(true)).Count);
	}

	private static string[] BadList(string which) => which switch
	{
		"empty" => [],
		"one blank entry" => [string.Empty],
		"one whitespace entry" => ["  \t"],
		"a blank entry after a good one" => ["Orders", " "],
		"a null entry" => ["Orders", null!],
		"too many entries" => [.. Enumerable.Range(0, PostgreSqlApiKeyStore.MAXIMUM_WORKFLOW_NAMES + 1).Select(static index => $"n{index}")],
		"an entry that is too long" => [new string('a', PostgreSqlApiKeyStore.MAXIMUM_WORKFLOW_NAME_LENGTH + 1)],
		_ => [string.Concat(Enumerable.Repeat("\U0001F600", PostgreSqlApiKeyStore.MAXIMUM_WORKFLOW_NAME_LENGTH + 1))],
	};

	private static string UniqueHub() => $"api-key-name-hub-{Guid.NewGuid():N}";

	private async Task<List<string[]>> ReadStoredNamesAsync(string hub, CancellationToken cancellationToken)
	{
		NpgsqlCommand read = fixture.DataSource.CreateCommand("SELECT workflow_names FROM workflow.api_keys WHERE hub_name = @hub");
		await using (read.ConfigureAwait(false))
		{
			_ = read.Parameters.AddWithValue("hub", hub);
			NpgsqlDataReader reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<string[]> stored = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					stored.Add(await reader.GetFieldValueAsync<string[]>(0, cancellationToken).ConfigureAwait(false));
				}

				return stored;
			}
		}
	}
}
