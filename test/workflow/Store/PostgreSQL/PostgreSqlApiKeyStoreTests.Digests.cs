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

public sealed partial class PostgreSqlApiKeyStoreTests
{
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
}
