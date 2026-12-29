// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Security.Cryptography;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves what <see cref="IOpsRotaPlusAcknowledgeTokenStore"/> promises: finding a token changes nothing, a token is used
/// once and never for a resolved alert, and only its hash is kept. Each expectation comes from the
/// XML documentation of that interface.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is a fixed literal of this class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcknowledgeTokenStoreTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	private const int CONCURRENT_CALLS = 8;

	private static readonly AlertActor _actor = new() { Name = "tokens" };

	[Fact]
	public async Task FindAsync_Twice_ChangesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		Alert alert = await new AlertSeed(fixture).AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = Guid.NewGuid();
		byte[] hash = await CreateTokenAsync(store, alert.Id, userId, cancellationToken).ConfigureAwait(true);

		AcknowledgeToken? first = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);
		AcknowledgeToken? second = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.Equal(new AcknowledgeToken { AlertId = alert.Id, UserId = userId, State = AcknowledgeTokenState.Unused, AlertStatus = AlertStatus.Open }, first);
		Assert.Equal(first, second);
		Assert.NotNull(await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task FindAsyncAndConsumeAsync_OfAnUnknownHash_AnswerNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		byte[] hash = RandomNumberGenerator.GetBytes(IOpsRotaPlusAcknowledgeTokenStore.TokenHashLength);

		Assert.Null(await store.FindAsync(hash, cancellationToken).ConfigureAwait(true));
		Assert.Null(await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ConsumeAsync_Twice_AnswersOnce()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		Alert alert = await new AlertSeed(fixture).AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = Guid.NewGuid();
		byte[] hash = await CreateTokenAsync(store, alert.Id, userId, cancellationToken).ConfigureAwait(true);

		AcknowledgeTokenUse? first = await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true);
		AcknowledgeTokenUse? second = await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true);
		AcknowledgeToken? found = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.Equal(new AcknowledgeTokenUse { AlertId = alert.Id, UserId = userId }, first);
		Assert.Null(second);
		Assert.Equal(AcknowledgeTokenState.Used, found?.State);
	}

	[Fact]
	public async Task ConsumeAsync_Concurrently_AnswersOneCaller()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		Alert alert = await new AlertSeed(fixture).AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] hash = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken).ConfigureAwait(true);

		AcknowledgeTokenUse?[] uses = await Task.WhenAll(Enumerable.Range(0, CONCURRENT_CALLS)
			.Select(_ => Task.Run(() => store.ConsumeAsync(hash, cancellationToken), cancellationToken))).ConfigureAwait(true);

		Assert.Single(uses, static use => use is not null);
	}

	[Fact]
	public async Task ConsumeAsync_OfAnExpiredToken_UsesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		Alert alert = await new AlertSeed(fixture).AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] hash = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken, DateTime.UtcNow.AddMinutes(-1)).ConfigureAwait(true);

		AcknowledgeTokenUse? use = await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true);
		AcknowledgeToken? found = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.Null(use);
		Assert.Equal(AcknowledgeTokenState.Expired, found?.State);
		Assert.Equal(1L, await ScalarAsync("SELECT count(*) FROM opsrotaplus.ack_tokens WHERE token_hash = @hash AND used_at IS NULL", hash, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task FindAsync_OfAUsedTokenThatExpired_AnswersExpired()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		Alert alert = await new AlertSeed(fixture).AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] hash = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken).ConfigureAwait(true);
		_ = await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true);
		_ = await ScalarAsync("UPDATE opsrotaplus.ack_tokens SET expires_at = CURRENT_TIMESTAMP - INTERVAL '1 minute' WHERE token_hash = @hash", hash, cancellationToken).ConfigureAwait(true);

		AcknowledgeToken? found = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.Equal(AcknowledgeTokenState.Expired, found?.State);
	}

	// The caller acknowledges first and uses the token afterwards.
	[Fact]
	public async Task ConsumeAsync_OfAnAcknowledgedAlert_UsesTheTokenAndFindSaysWhen()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		Guid userId = Guid.NewGuid();
		byte[] hash = await CreateTokenAsync(store, alert.Id, userId, cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(alert.Id, _actor, cancellationToken).ConfigureAwait(true);
		Alert? acknowledged = await seed.Store.GetAsync(alert.Id, cancellationToken).ConfigureAwait(true);

		AcknowledgeTokenUse? use = await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true);
		AcknowledgeToken? found = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.Equal(new AcknowledgeTokenUse { AlertId = alert.Id, UserId = userId }, use);
		Assert.Equal(AcknowledgeTokenState.Used, found?.State);
		Assert.Equal(AlertStatus.Acknowledged, found?.AlertStatus);
		Assert.Equal(acknowledged?.AcknowledgedAt, found?.AlertAcknowledgedAt);
		Assert.NotNull(found?.AlertAcknowledgedAt);
	}

	// A missed deadline and a reassignment make an acknowledged alert open again. The link that was used for it must not
	// take it a second time; a link nobody used still can.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ConsumeAsync_OfAUsedTokenWhoseAlertIsOpenAgain_UsesNothing(bool reassigned)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] used = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken).ConfigureAwait(true);
		byte[] unused = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.AcknowledgeAsync(alert.Id, _actor, cancellationToken).ConfigureAwait(true);
		_ = await store.ConsumeAsync(used, cancellationToken).ConfigureAwait(true);

		if (reassigned)
		{
			Guid group = await seed.AssignmentGroupAsync(cancellationToken).ConfigureAwait(true);
			Assert.NotNull(await seed.Store.ReassignAsync(alert.Id, group, 1, cancellationToken).ConfigureAwait(true));
		}
		else
		{
			Assert.True(await seed.Store.ReopenForDeadlineAsync(alert.Id, 1, DateTime.UtcNow, cancellationToken).ConfigureAwait(true));
		}

		AcknowledgeToken? found = await store.FindAsync(used, cancellationToken).ConfigureAwait(true);

		Assert.Equal((AcknowledgeTokenState.Used, AlertStatus.Open), (found!.State, found.AlertStatus));
		Assert.Null(await store.ConsumeAsync(used, cancellationToken).ConfigureAwait(true));
		Assert.NotNull(await store.ConsumeAsync(unused, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ConsumeAsync_OfAResolvedAlert_UsesNothing()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] hash = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.ResolveAsync(alert.Id, _actor, cancellationToken).ConfigureAwait(true);

		AcknowledgeTokenUse? use = await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true);
		AcknowledgeToken? found = await store.FindAsync(hash, cancellationToken).ConfigureAwait(true);

		Assert.Null(use);
		Assert.Equal(AlertStatus.Resolved, found?.AlertStatus);
		Assert.Equal(AcknowledgeTokenState.Unused, found?.State);
	}

	[Fact]
	public async Task ConsumeAsync_OfAnUnacknowledgedAlert_UsesTheToken()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		AlertSeed seed = new(fixture);
		Alert alert = await seed.AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] hash = await CreateTokenAsync(store, alert.Id, Guid.NewGuid(), cancellationToken).ConfigureAwait(true);
		_ = await seed.Store.MarkUnacknowledgedAsync(alert.Id, 1, cancellationToken).ConfigureAwait(true);

		Assert.NotNull(await store.ConsumeAsync(hash, cancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task CreateAsync_KeepsOnlyTheHash()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		Alert alert = await new AlertSeed(fixture).AlertAsync(cancellationToken).ConfigureAwait(true);
		byte[] token = RandomNumberGenerator.GetBytes(32);
		byte[] hash = SHA256.HashData(token);
		await store.CreateAsync(
			new AcknowledgeTokenCreateRequest { TokenHash = hash, AlertId = alert.Id, UserId = Guid.NewGuid(), ExpiresAt = DateTime.UtcNow.AddHours(24) },
			cancellationToken).ConfigureAwait(true);

		string row = Assert.IsType<string>(await ScalarAsync("SELECT t::TEXT FROM opsrotaplus.ack_tokens AS t WHERE token_hash = @hash", hash, cancellationToken).ConfigureAwait(true));

		Assert.Contains(Convert.ToHexStringLower(hash), row, StringComparison.Ordinal);
		Assert.DoesNotContain(Convert.ToHexStringLower(token), row, StringComparison.Ordinal);
		Assert.DoesNotContain(Base64Url.EncodeToString(token), row, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(31)]
	[InlineData(33)]
	public async Task EveryMember_WithAHashOfTheWrongLength_Throws(int length)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		OpsRotaPlusAcknowledgeTokenStore store = CreateStore();
		byte[] hash = new byte[length];

		await Assert.ThrowsAsync<ArgumentException>(() => store.CreateAsync(
			new AcknowledgeTokenCreateRequest { TokenHash = hash, AlertId = Guid.NewGuid(), UserId = Guid.NewGuid(), ExpiresAt = DateTime.UtcNow }, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => store.FindAsync(hash, cancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentException>(() => store.ConsumeAsync(hash, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task CreateAsync_WithAnEmptyUser_Throws()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		await Assert.ThrowsAsync<ArgumentException>(() => CreateTokenAsync(CreateStore(), Guid.NewGuid(), Guid.Empty, cancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task AddOpsRotaPlusPostgreSQL_RegistersTheIntakeInterfaces()
	{
		ServiceCollection services = [];
		services.AddSingleton(fixture.DataSource);
		services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		services.AddOpsRotaPlusPostgreSQL();
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusAcknowledgeTokenStore>());
			Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusAlertIntakeStore>());
			Assert.NotNull(provider.GetRequiredService<IOpsRotaPlusAlertQueries>());
		}
	}

	private OpsRotaPlusAcknowledgeTokenStore CreateStore() => new(fixture.DataSource);

	private static async Task<byte[]> CreateTokenAsync(
		OpsRotaPlusAcknowledgeTokenStore store,
		Guid alertId,
		Guid userId,
		CancellationToken cancellationToken,
		DateTime? expiresAt = null)
	{
		byte[] hash = RandomNumberGenerator.GetBytes(IOpsRotaPlusAcknowledgeTokenStore.TokenHashLength);
		await store.CreateAsync(
			new AcknowledgeTokenCreateRequest { TokenHash = hash, AlertId = alertId, UserId = userId, ExpiresAt = expiresAt ?? DateTime.UtcNow.AddHours(24) },
			cancellationToken).ConfigureAwait(false);

		return hash;
	}

	private async Task<object?> ScalarAsync(string sql, byte[] hash, CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("@hash", hash);

			return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
