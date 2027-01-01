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
/// the <c>workflow</c> scripts, against a real PostgreSQL container: the database receives and keeps only a MAC under the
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
public sealed partial class PostgreSqlApiKeyStoreTests(PostgreSqlContainerFixture fixture)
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

	/// <summary>
	/// A key that holds every scope of the API except the store and admin ones is 534 characters long, so the column takes
	/// more than that, up to 1000.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CreateKey_WithScopesUpToAThousandCharacters_KeepsThemAll()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string hub = UniqueHub();
		string longest = string.Join(' ', Enumerable.Repeat("workflow.read", 70)).PadRight(1000, 's');

		ApiKeyCreated created = await Store.CreateKeyAsync(hub, "worker-1", longest, ct).ConfigureAwait(true);

		Assert.Equal(longest, await Store.ValidateKeyAsync(hub, created.RawKey, ct).ConfigureAwait(true));
		WorkflowStoreException refused = await Assert.ThrowsAnyAsync<WorkflowStoreException>(
			() => Store.CreateKeyAsync(hub, "worker-2", longest + "s", ct)).ConfigureAwait(true);
		Assert.Equal(PostgresErrorCodes.CheckViolation, Assert.IsType<PostgresException>(refused.InnerException).SqlState);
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
