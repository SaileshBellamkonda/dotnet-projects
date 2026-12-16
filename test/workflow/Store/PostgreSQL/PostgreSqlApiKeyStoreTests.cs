// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves <see cref="PostgreSqlApiKeyStore"/> — and, through it, the four <c>WORKFLOW.*_API_KEY*</c> routines in
/// the <c>workflow</c> scripts — against a real PostgreSQL container: the database receives and keeps only a MAC under the
/// application's pepper and never the raw key, validation round-trips correctly and respects hub isolation, and
/// revocation is both effective and reported against an unknown key.
/// </summary>
/// <remarks>
/// Not in the conformance kit, deliberately — <see cref="IWorkflowApiKeyStore"/> is independent of
/// <see cref="IWorkflowStore"/> by design (see its own remarks) and has no per-provider substitutability to prove
/// here; PostgreSQL is currently the only implementation.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is fixed and literal; every value is parameterized.")]
public sealed class PostgreSqlApiKeyStoreTests(PostgreSqlContainerFixture fixture)
{
	/// <summary>A server nothing listens on: any call that opens a connection fails.</summary>
	private const string UNREACHABLE = "Host=127.0.0.1;Port=1;Timeout=2;Username=nobody;Password=nobody";

	/// <summary>A second low-entropy pepper: the base64 of the ASCII text <c>fedcba9876543210fedcba9876543210</c>.</summary>
	private const string OTHER_PEPPER = "ZmVkY2JhOTg3NjU0MzIxMGZlZGNiYTk4NzY1NDMyMTA=";

	private const string CREATE_PROCEDURE = "CALL workflow.sp_create_api_key(@hub, 'name', 'scope', @public_id, @digest, @version, NULL, NULL, NULL)";

	private PostgreSqlApiKeyStore Store => ApiKeyStoreTestPlatform.CreateStore(fixture.DataSource);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_ReturnsTheRawKeyOnce_AndValidatesAgainstItAfterward()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();

		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		Assert.NotEqual(Guid.Empty, created.Id);
		Assert.Equal(hub, created.HubName);
		Assert.StartsWith("wfk_", created.RawKey, StringComparison.Ordinal);
		Assert.StartsWith(created.KeyPrefix, created.RawKey, StringComparison.Ordinal);

		string? scopes = await Store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true);

		Assert.Equal("workflow.store", scopes);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListKeys_NeverReturnsTheHashOrRawValue_OnlyMetadata()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		IReadOnlyList<ApiKeyMetadata> keys = await Store.ListKeysAsync(hub, ct).ConfigureAwait(true);

		ApiKeyMetadata metadata = Assert.Single(keys);
		Assert.Equal(created.Id, metadata.Id);
		Assert.Equal(created.KeyPrefix, metadata.KeyPrefix);
		Assert.True(metadata.IsActive);
		// ApiKeyMetadata has no hash/raw-key property at all - structurally impossible to leak either one here.
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_AWrongPresentedKey_ReturnsNull()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		string? scopes = await Store.ValidateKeyAsync(hub, "wfk_not-the-real-key-value-1234", ct).ConfigureAwait(true);

		Assert.Null(scopes);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_ADifferentHubThanTheKeyAuthorizes_ReturnsNull()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string issuingHub = UniqueHub();
		string otherHub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(issuingHub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		string? scopes = await Store.ValidateKeyAsync(otherHub, created.RawKey, ct).ConfigureAwait(true);

		Assert.Null(scopes);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RevokeKey_TheKeyStopsAuthenticating_AndNoLongerAppearsInTheList()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		await Store.RevokeKeyAsync(hub, created.Id, ct).ConfigureAwait(true);

		Assert.Null(await Store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		Assert.Empty(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RevokeKey_UnknownKeyId_ThrowsApiKeyNotFoundException()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<ApiKeyNotFoundException>(
			() => Store.RevokeKeyAsync(UniqueHub(), Guid.NewGuid(), ct)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListKeys_OnlyReturnsKeysForTheRequestedHub()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hubA = UniqueHub();
		string hubB = UniqueHub();
		await Store.CreateKeyAsync(hubA, "worker-a", "workflow.store", ct).ConfigureAwait(true);
		await Store.CreateKeyAsync(hubB, "worker-b", "workflow.store", ct).ConfigureAwait(true);

		IReadOnlyList<ApiKeyMetadata> keysForA = await Store.ListKeysAsync(hubA, ct).ConfigureAwait(true);

		Assert.Equal("worker-a", Assert.Single(keysForA).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_DeactivatesEveryKeyTheHubIssued()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		PostgreSqlWorkflowStoreOptions options = new() { HubName = hub, EnableListenNotify = false };
		PostgreSqlWorkflowStore workflowStore = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (workflowStore.ConfigureAwait(true))
		{
			await workflowStore.CreateIfNotExistsAsync(ct).ConfigureAwait(true);

			await workflowStore.DeleteAsync(ct).ConfigureAwait(true);

			// SP_DELETE_HUB deactivates rather than deletes the row (FN_LIST_API_KEYS only ever returns active
			// keys, so an empty list here is the same signal RevokeKey_... asserts, not proof of deletion by
			// itself) -- a hub re-created under the same name must never silently inherit a still-active key
			// issued to the deleted one.
			Assert.Empty(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_LeavesOtherHubsKeysActive()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string deletedHub = UniqueHub();
		string survivingHub = UniqueHub();
		await Store.CreateKeyAsync(deletedHub, "worker-a", "workflow.store", ct).ConfigureAwait(true);
		await Store.CreateKeyAsync(survivingHub, "worker-b", "workflow.store", ct).ConfigureAwait(true);

		PostgreSqlWorkflowStoreOptions options = new() { HubName = deletedHub, EnableListenNotify = false };
		PostgreSqlWorkflowStore workflowStore = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (workflowStore.ConfigureAwait(true))
		{
			await workflowStore.CreateIfNotExistsAsync(ct).ConfigureAwait(true);

			await workflowStore.DeleteAsync(ct).ConfigureAwait(true);

			Assert.Empty(await Store.ListKeysAsync(deletedHub, ct).ConfigureAwait(true));
			Assert.Single(await Store.ListKeysAsync(survivingHub, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task DeleteHub_OfAHubWithoutARow_LeavesItsKeysActive()
	{
		// The application role may run the deletion for any name, so only a hub that was there to delete loses its keys.
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		PostgreSqlWorkflowStoreOptions options = new() { HubName = hub, EnableListenNotify = false };
		PostgreSqlWorkflowStore workflowStore = new(fixture.DataSource, Options.Create(options), NullLogger<PostgreSqlWorkflowStore>.Instance);
		await using (workflowStore.ConfigureAwait(true))
		{
			await workflowStore.DeleteAsync(ct).ConfigureAwait(true);

			Assert.Single(await Store.ListKeysAsync(hub, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_TheRawKeyIsAPublicIdAndASecret_AndTheStoredPrefixIsThePublicPart()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		ApiKeyCreated created = await Store.CreateKeyAsync(UniqueHub(), "worker-1", "workflow.store", ct).ConfigureAwait(true);

		Assert.Matches("^wfk_[a-z0-9]{12}_[A-Za-z0-9_-]{43}$", created.RawKey);
		Assert.Equal(created.RawKey[..16], created.KeyPrefix);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_APresentedKeyShorterThanAnyIssuedOne_ReturnsNullWithoutARoundTrip()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create(UNREACHABLE);
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);

			Assert.Null(await store.ValidateKeyAsync(UniqueHub(), "wfk_15-chars-xx", ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task KeyCalls_WhenTheDatabaseCannotBeReached_ThrowTheStoresOwnExceptionType()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create(UNREACHABLE);
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);
			string hub = UniqueHub();

			_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct)).ConfigureAwait(true);
			_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => store.ListKeysAsync(hub, ct)).ConfigureAwait(true);
			_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => store.ValidateKeyAsync(hub, WellFormedKey(NewPublicId()), ct)).ConfigureAwait(true);
			_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(() => store.RevokeKeyAsync(hub, Guid.NewGuid(), ct)).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RevokeKey_NamingAnotherHub_ThrowsAndLeavesTheKeyActive()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<ApiKeyNotFoundException>(() => Store.RevokeKeyAsync(UniqueHub(), created.Id, ct)).ConfigureAwait(true);

		Assert.Equal("workflow.store", await Store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_StoresTheHmacSha3OfHubAndKey_UnderTheConfiguredPepperVersion()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(
			fixture.DataSource,
			new PostgreSqlApiKeyStoreOptions { Pepper = ApiKeyStoreTestPlatform.TEST_PEPPER, PepperVersion = 7 });

		ApiKeyCreated created = await store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		(byte[] digest, short version) = await ReadDigestAsync(created.Id, ct).ConfigureAwait(true);
		Assert.Equal(Mac(ApiKeyStoreTestPlatform.TEST_PEPPER, hub, created.RawKey), digest);
		Assert.Equal((short)7, version);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_NoColumnHoldsTheRawKeyOrTheSecret()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		ApiKeyCreated created = await Store.CreateKeyAsync(UniqueHub(), "worker-1", "workflow.store", ct).ConfigureAwait(true);

		NpgsqlCommand read = fixture.DataSource.CreateCommand("SELECT row_to_json(k)::TEXT FROM workflow.api_keys AS k WHERE id = @id");
		await using (read.ConfigureAwait(true))
		{
			_ = read.Parameters.AddWithValue("id", created.Id);

			string row = Assert.IsType<string>(await read.ExecuteScalarAsync(ct).ConfigureAwait(true));

			string secret = created.RawKey[17..];
			Assert.DoesNotContain(created.RawKey, row, StringComparison.Ordinal);
			Assert.DoesNotContain(secret, row, StringComparison.Ordinal);
			Assert.DoesNotContain(Convert.ToHexStringLower(Encoding.ASCII.GetBytes(secret)), row, StringComparison.Ordinal);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task KeyCalls_SendTheDatabaseNoRawKey_EvenWithParameterLoggingOn()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		using CapturingLoggerFactory log = new();
		NpgsqlDataSourceBuilder builder = new(fixture.ConnectionString);
		_ = builder.UseLoggerFactory(log).EnableParameterLogging();
		NpgsqlDataSource logged = builder.Build();
		await using (logged.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(logged);
			string hub = UniqueHub();

			ApiKeyCreated created = await store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);
			Assert.Equal("workflow.store", await store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));

			// The hub name proves that parameter values were captured at all.
			Assert.Contains(log.Messages, message => message.Contains(hub, StringComparison.Ordinal));
			Assert.DoesNotContain(log.Messages, message => message.Contains(created.RawKey[17..], StringComparison.Ordinal));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_AKeyIssuedUnderAnotherPepper_ReturnsNull()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);
		PostgreSqlApiKeyStore other = ApiKeyStoreTestPlatform.CreateStore(fixture.DataSource, OTHER_PEPPER);

		Assert.Null(await other.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		Assert.Equal("workflow.store", await Store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_AKeyIssuedUnderAnAcceptedPepper_Validates_AndStopsWhenThatPepperIsRemoved()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);
		PostgreSqlApiKeyStore rotated = ApiKeyStoreTestPlatform.CreateStore(
			fixture.DataSource,
			new PostgreSqlApiKeyStoreOptions
			{
				Pepper = OTHER_PEPPER,
				PepperVersion = 2,
				AcceptedPeppers = [new PostgreSqlApiKeyStorePepper { Version = 1, Value = ApiKeyStoreTestPlatform.TEST_PEPPER }],
			});

		ApiKeyCreated reissued = await rotated.CreateKeyAsync(hub, "worker-1", "workflow.admin", ct).ConfigureAwait(true);

		Assert.Equal("workflow.store", await rotated.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		Assert.Equal("workflow.admin", await rotated.ValidateKeyAsync(hub, reissued.RawKey, ct).ConfigureAwait(true));
		Assert.Equal((short)2, (await ReadDigestAsync(reissued.Id, ct).ConfigureAwait(true)).Version);

		PostgreSqlApiKeyStore retired = ApiKeyStoreTestPlatform.CreateStore(
			fixture.DataSource,
			new PostgreSqlApiKeyStoreOptions { Pepper = OTHER_PEPPER, PepperVersion = 2 });

		Assert.Null(await retired.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		Assert.Equal("workflow.admin", await retired.ValidateKeyAsync(hub, reissued.RawKey, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_ARowRepointedToAnotherHub_ReturnsNull()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string otherHub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

		NpgsqlCommand repoint = fixture.DataSource.CreateCommand("UPDATE workflow.api_keys SET hub_name = @hub WHERE id = @id");
		await using (repoint.ConfigureAwait(true))
		{
			_ = repoint.Parameters.AddWithValue("hub", otherHub);
			_ = repoint.Parameters.AddWithValue("id", created.Id);
			Assert.Equal(1, await repoint.ExecuteNonQueryAsync(ct).ConfigureAwait(true));
		}

		Assert.Null(await Store.ValidateKeyAsync(otherHub, created.RawKey, ct).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKeyProcedure_ADigestComputedWithoutThePepper_NeverValidates()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlApiKeyStore store = Store;
		string hub = UniqueHub();
		string publicId = NewPublicId();
		string chosenKey = WellFormedKey(publicId);
		byte[] input = [.. Encoding.UTF8.GetBytes(hub), 0, .. Encoding.ASCII.GetBytes(chosenKey)];

		// What a role that may call the procedure, but holds no pepper, can compute.
		foreach (byte[] forged in (byte[][])[SHA3_256.HashData(Encoding.ASCII.GetBytes(chosenKey)), SHA3_256.HashData(input)])
		{
			string forgedId = NewPublicId();
			await CallCreateProcedureAsync(hub, forgedId, forged, 1, ct).ConfigureAwait(true);

			Assert.Null(await store.ValidateKeyAsync(hub, WellFormedKey(forgedId), ct).ConfigureAwait(true));
		}

		// The control: the same call with the MAC under the pepper does validate, so the nulls above are the pepper's doing.
		await CallCreateProcedureAsync(hub, publicId, Mac(ApiKeyStoreTestPlatform.TEST_PEPPER, hub, chosenKey), 1, ct).ConfigureAwait(true);
		Assert.Equal("scope", await store.ValidateKeyAsync(hub, chosenKey, ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("abcdefgh1234", 31, (short)1)]
	[InlineData("abcdefgh1234", 33, (short)1)]
	[InlineData("abcdefgh1234", null, (short)1)]
	[InlineData("abcdefgh1234", 32, (short)0)]
	[InlineData("abcdefgh1234", 32, null)]
	[InlineData("short", 32, (short)1)]
	[InlineData("ABCDEFGH1234", 32, (short)1)]
	[InlineData(null, 32, (short)1)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKeyProcedure_RefusesAMalformedDigestVersionOrPublicId(string? publicId, int? digestLength, short? version)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		byte[]? digest = digestLength is { } length ? [.. Enumerable.Repeat((byte)0xAB, length)] : null;

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => CallCreateProcedureAsync(UniqueHub(), publicId, digest, version, ct)).ConfigureAwait(true);

		Assert.Equal("22023", exception.SqlState);
		Assert.DoesNotContain("abab", exception.MessageText, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("abcdefgh1234", exception.MessageText, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKeyProcedure_ADuplicatePublicId_Raises23505()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string publicId = NewPublicId();
		await CallCreateProcedureAsync(UniqueHub(), publicId, new byte[32], 1, ct).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => CallCreateProcedureAsync(UniqueHub(), publicId, new byte[32], 1, ct)).ConfigureAwait(true);

		Assert.Equal("23505", exception.SqlState);
		Assert.Equal("uq_api_keys_key_prefix", exception.ConstraintName);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_ATakenPublicId_IsReplacedOnceOnly(int collisions)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		PostgreSqlApiKeyStore store = Store;
		string hub = UniqueHub();
		string name = $"collide_{Guid.NewGuid():N}";

		// A real collision cannot be arranged, so a trigger reports one for this hub's first insert or inserts.
		await ExecuteAsync(
			$$"""
			CREATE SEQUENCE public.{{name}};
			GRANT USAGE ON SEQUENCE public.{{name}} TO PUBLIC;
			CREATE FUNCTION public.{{name}}() RETURNS TRIGGER LANGUAGE plpgsql AS $BODY$
			BEGIN
				IF nextval('public.{{name}}') <= {{collisions}} THEN
					RAISE unique_violation USING CONSTRAINT = 'uq_api_keys_key_prefix';
				END IF;
				RETURN NEW;
			END
			$BODY$;
			CREATE TRIGGER {{name}} BEFORE INSERT ON workflow.api_keys
				FOR EACH ROW WHEN (NEW.hub_name = '{{hub}}') EXECUTE FUNCTION public.{{name}}();
			""",
			ct).ConfigureAwait(true);
		try
		{
			if (collisions == 1)
			{
				ApiKeyCreated created = await store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);

				Assert.Equal("workflow.store", await store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
			}
			else
			{
				_ = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
					() => store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct)).ConfigureAwait(true);
			}

			NpgsqlCommand attempts = fixture.DataSource.CreateCommand($"SELECT last_value FROM public.{name}");
			await using (attempts.ConfigureAwait(true))
			{
				Assert.Equal(2L, await attempts.ExecuteScalarAsync(ct).ConfigureAwait(true));
			}
		}
		finally
		{
			await ExecuteAsync(
				$"DROP TRIGGER {name} ON workflow.api_keys; DROP FUNCTION public.{name}(); DROP SEQUENCE public.{name};",
				CancellationToken.None).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateFunction_MatchesOnlyThePairOfVersionAndDigest_ForItsOwnHub()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", "workflow.store", ct).ConfigureAwait(true);
		byte[] mac = Mac(ApiKeyStoreTestPlatform.TEST_PEPPER, hub, created.RawKey);
		byte[] other = new byte[32];

		Assert.Equal(1L, await CountMatchesAsync(hub, created.KeyPrefix, [1], [mac], ct).ConfigureAwait(true));
		Assert.Equal(1L, await CountMatchesAsync(hub, created.KeyPrefix, [2, 1], [other, mac], ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountMatchesAsync(hub, created.KeyPrefix, [2], [mac], ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountMatchesAsync(hub, created.KeyPrefix, [1, 2], [other, mac], ct).ConfigureAwait(true));
		Assert.Equal(0L, await CountMatchesAsync(UniqueHub(), created.KeyPrefix, [1], [mac], ct).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("ARRAY[1]::SMALLINT[]", "ARRAY[sha256('a'), sha256('b')]")]
	[InlineData("ARRAY[]::SMALLINT[]", "ARRAY[]::BYTEA[]")]
	[InlineData("ARRAY[1,2,3,4,5]::SMALLINT[]", "array_fill(sha256('a'), ARRAY[5])")]
	[InlineData("ARRAY[1]::SMALLINT[]", "ARRAY[substr(sha256('a'), 1, 31)]")]
	[InlineData("ARRAY[0]::SMALLINT[]", "ARRAY[sha256('a')]")]
	[InlineData("ARRAY[NULL]::SMALLINT[]", "ARRAY[sha256('a')]")]
	[InlineData("ARRAY[1]::SMALLINT[]", "ARRAY[NULL]::BYTEA[]")]
	[InlineData("NULL::SMALLINT[]", "ARRAY[sha256('a')]")]
	[InlineData("ARRAY[1]::SMALLINT[]", "NULL::BYTEA[]")]
	[InlineData("ARRAY[ARRAY[1]]::SMALLINT[]", "ARRAY[ARRAY[sha256('a')]]")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateFunction_RefusesMismatchedArrays(string versions, string digests)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"SELECT * FROM workflow.fn_validate_api_key('hub', 'wfk_abcdefgh1234', {versions}, {digests})", ct)).ConfigureAwait(true);

		Assert.Equal("22023", exception.SqlState);
	}

	[Theory]
	[InlineData("59 characters")]
	[InlineData("61 characters")]
	[InlineData("a trailing line feed")]
	[InlineData("an upper-case public id")]
	[InlineData("no wfk_")]
	[InlineData("padding")]
	[InlineData("a plus sign")]
	[InlineData("a slash")]
	[InlineData("a hub of 1021 bytes")]
	[InlineData("a hub of 256 characters")]
	[InlineData("a hub with a lone surrogate")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ValidateKey_AMalformedKey_ReturnsNullWithoutARoundTrip(string flaw)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string key = WellFormedKey("abcdefgh1234");
		(string hub, string presented) = flaw switch
		{
			"59 characters" => ("hub", key[..^1]),
			"61 characters" => ("hub", key + "A"),
			"a trailing line feed" => ("hub", key + "\n"),
			"an upper-case public id" => ("hub", WellFormedKey("ABCDEFGH1234")),
			"no wfk_" => ("hub", "abc_" + key[4..]),
			"padding" => ("hub", key[..^1] + "="),
			"a plus sign" => ("hub", key[..^1] + "+"),
			"a slash" => ("hub", key[..^1] + "/"),
			"a hub of 1021 bytes" => (new string('h', 1021), key),
			"a hub of 256 characters" => (new string('h', 256), key),
			"a hub with a lone surrogate" => ("hub-\uD800", key),
			_ => throw new ArgumentOutOfRangeException(nameof(flaw), flaw, null),
		};
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create(UNREACHABLE);
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);

			Assert.Null(await store.ValidateKeyAsync(hub, presented, ct).ConfigureAwait(true));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_AHubNameOver255Characters_IsRefusedWithoutARoundTrip()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlDataSource unreachable = NpgsqlDataSource.Create(UNREACHABLE);
		await using (unreachable.ConfigureAwait(true))
		{
			PostgreSqlApiKeyStore store = ApiKeyStoreTestPlatform.CreateStore(unreachable);

			ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(
				() => store.CreateKeyAsync(new string('h', 256), "worker-1", "workflow.store", ct)).ConfigureAwait(true);

			Assert.Equal("hubName", exception.ParamName);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task KeyRoutines_TakeNoRawKey()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		NpgsqlCommand read = fixture.DataSource.CreateCommand(
			"""
			SELECT num_nonnulls(
					to_regprocedure('workflow.sp_create_api_key(text,text,text,text,text,uuid,text,timestamptz)'),
					to_regprocedure('workflow.fn_validate_api_key(text,text,text)'))
				+ (SELECT count(*)::INTEGER
					FROM pg_proc AS p
					WHERE p.pronamespace = 'workflow'::REGNAMESPACE AND p.proargnames && ARRAY['p_raw_key', 'p_presented_key'])
			""");
		await using (read.ConfigureAwait(true))
		{
			Assert.Equal(0, await read.ExecuteScalarAsync(ct).ConfigureAwait(true));
		}
	}

	private static string UniqueHub() => $"api-key-hub-{Guid.NewGuid():N}";

	private static string NewPublicId() => Guid.NewGuid().ToString("N")[..12];

	private static string WellFormedKey(string publicId) => $"wfk_{publicId}_{new string('A', 43)}";

	// The format written out again, so that a change to the store's own computation does not go unnoticed.
	private static byte[] Mac(string pepper, string hub, string rawKey)
		=> HMACSHA3_256.HashData(Convert.FromBase64String(pepper), (byte[])[.. Encoding.UTF8.GetBytes(hub), 0, .. Encoding.ASCII.GetBytes(rawKey)]);

	private async Task<(byte[] Digest, short Version)> ReadDigestAsync(Guid id, CancellationToken cancellationToken)
	{
		NpgsqlCommand read = fixture.DataSource.CreateCommand("SELECT key_digest, pepper_version FROM workflow.api_keys WHERE id = @id");
		await using (read.ConfigureAwait(false))
		{
			_ = read.Parameters.AddWithValue("id", id);
			NpgsqlDataReader reader = await read.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));
				return (
					await reader.GetFieldValueAsync<byte[]>(0, cancellationToken).ConfigureAwait(false),
					await reader.GetFieldValueAsync<short>(1, cancellationToken).ConfigureAwait(false));
			}
		}
	}

	private async Task CallCreateProcedureAsync(string hub, string? publicId, byte[]? digest, short? version, CancellationToken cancellationToken)
	{
		NpgsqlCommand create = fixture.DataSource.CreateCommand(CREATE_PROCEDURE);
		await using (create.ConfigureAwait(false))
		{
			_ = create.Parameters.AddWithValue("hub", hub);
			_ = create.Parameters.AddWithValue("public_id", NpgsqlTypes.NpgsqlDbType.Text, (object?)publicId ?? DBNull.Value);
			_ = create.Parameters.AddWithValue("digest", NpgsqlTypes.NpgsqlDbType.Bytea, (object?)digest ?? DBNull.Value);
			_ = create.Parameters.AddWithValue("version", NpgsqlTypes.NpgsqlDbType.Smallint, version.HasValue ? (object)version.Value : DBNull.Value);

			_ = await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<long> CountMatchesAsync(string hub, string prefix, short[] versions, byte[][] digests, CancellationToken cancellationToken)
	{
		NpgsqlCommand count = fixture.DataSource.CreateCommand("SELECT count(*) FROM workflow.fn_validate_api_key(@hub, @prefix, @versions, @digests)");
		await using (count.ConfigureAwait(false))
		{
			_ = count.Parameters.AddWithValue("hub", hub);
			_ = count.Parameters.AddWithValue("prefix", prefix);
			_ = count.Parameters.AddWithValue("versions", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Smallint, versions);
			_ = count.Parameters.AddWithValue("digests", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Bytea, digests);

			return Assert.IsType<long>(await count.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));
		}
	}

	private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Keeps every message logged through it.</summary>
	private sealed class CapturingLoggerFactory : ILoggerFactory, ILogger
	{
		public ConcurrentQueue<string> Messages { get; } = new();

		public ILogger CreateLogger(string categoryName) => this;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			Messages.Enqueue(formatter(state, exception));

			// Npgsql logs the values as structured state too, whatever the message shows.
			if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
			{
				foreach (KeyValuePair<string, object?> pair in pairs)
				{
					foreach (object? value in pair.Value is object?[] values ? values : [pair.Value])
					{
						Messages.Enqueue(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
					}
				}
			}
		}

		public void Dispose()
		{
		}
	}
}
