// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Tests the store against a database. Each test has a namespace of its own.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenStoreDockerTests : IClassFixture<TokenStoreDatabaseFixture>, IDisposable
{
	private readonly TokenStoreDatabaseFixture _database;
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TokenStoreHost.TokenEndpoint _endpoint = new();
	private readonly HttpMessageInvoker _tokenClient;
	private readonly string _space = Guid.NewGuid().ToString("N");

	public TokenStoreDockerTests(TokenStoreDatabaseFixture database)
	{
		_database = database;
		_limit.CancelAfter(TimeSpan.FromMinutes(1));
		_tokenClient = new HttpMessageInvoker(_endpoint, disposeHandler: false);
	}

	public void Dispose()
	{
		_tokenClient.Dispose();
		_endpoint.Dispose();
		_limit.Dispose();
	}

	[Fact]
	public async Task AStoredState_IsReadByAnotherWorker()
	{
		using TokenStoreHost writer = await StartAsync();
		using TokenStoreHost reader = await StartAsync();
		OAuth2TokenState state = State("kept");

		_ = await writer.Store.UpdateAsync("key", (_, _) => ValueTask.FromResult(state), _limit.Token);

		Assert.Equal(state, await reader.Store.GetAsync("key", _limit.Token));
		Assert.Null(await reader.Store.GetAsync("other", _limit.Token));
	}

	[Fact]
	public async Task TwoWorkersAtOnce_AskForOneToken()
	{
		using TokenStoreHost first = await StartAsync();
		using TokenStoreHost second = await StartAsync();

		OAuth2AccessToken[] tokens = await Task.WhenAll(TokenAsync(first), TokenAsync(second));

		Assert.Equal(tokens[0].Value, tokens[1].Value);
		_ = Assert.Single(_endpoint.Requests);
	}

	[Fact]
	public async Task ATokenThatBothWorkersSawRejected_IsReplacedOnce()
	{
		using TokenStoreHost first = await StartAsync();
		using TokenStoreHost second = await StartAsync();
		OAuth2AccessToken refused = await TokenAsync(first);
		_ = await TokenAsync(second);

		OAuth2AccessToken[] tokens = await Task.WhenAll(TokenAsync(first, rejected: refused.Value), TokenAsync(second, rejected: refused.Value));

		Assert.Equal(tokens[0].Value, tokens[1].Value);
		Assert.NotEqual(refused.Value, tokens[0].Value);
		Assert.Equal(2, _endpoint.Requests.Count);
	}

	[Fact]
	public async Task AnotherEncryptionKey_FailsAndIsNotReadAsNothing()
	{
		using TokenStoreHost writer = await StartAsync();
		_ = await writer.Store.UpdateAsync("key", static (_, _) => ValueTask.FromResult(State("kept")), _limit.Token);
		using TokenStoreHost other = Host(TokenStoreHost.KeyB);

		_ = await Assert.ThrowsAnyAsync<Exception>(() => other.StartAsync(_limit.Token));
		_ = await Assert.ThrowsAnyAsync<Exception>(() => other.Store.GetAsync("key", _limit.Token).AsTask());
	}

	[Fact]
	public async Task ThePreviousKey_StillReads()
	{
		using TokenStoreHost writer = await StartAsync();
		OAuth2TokenState state = State("kept");
		_ = await writer.Store.UpdateAsync("key", (_, _) => ValueTask.FromResult(state), _limit.Token);
		using TokenStoreHost rotated = Host(TokenStoreHost.KeyB, previousKey: TokenStoreHost.KeyA);
		await rotated.StartAsync(_limit.Token);

		Assert.Equal(state, await rotated.Store.GetAsync("key", _limit.Token));
	}

	[Fact]
	public async Task AChangedConfiguredRefreshToken_WinsOverTheStoredOne()
	{
		using TokenStoreHost before = await StartAsync();
		OAuth2AccessToken old = await TokenAsync(before, refreshToken: "configured-1");
		using TokenStoreHost after = await StartAsync();

		_ = await TokenAsync(after, rejected: old.Value, refreshToken: "configured-2");

		Assert.Contains("refresh_token=configured-2", _endpoint.Requests[^1], StringComparison.Ordinal);
	}

	[Fact]
	public async Task TwoNamespaces_DoNotShareARow()
	{
		using TokenStoreHost mine = await StartAsync();
		using TokenStoreHost theirs = Host(TokenStoreHost.KeyA, space: _space + "-other");
		await theirs.StartAsync(_limit.Token);

		_ = await mine.Store.UpdateAsync("key", static (_, _) => ValueTask.FromResult(State("mine")), _limit.Token);

		Assert.Null(await theirs.Store.GetAsync("key", _limit.Token));
	}

	[Fact]
	public async Task ADatabaseWithoutTheSchema_StopsTheHost()
	{
		NpgsqlConnectionStringBuilder empty = new(_database.RequireConnectionString()) { Database = "empty_" + _space };
		using (NpgsqlDataSource server = NpgsqlDataSource.Create(_database.RequireConnectionString()))
		{
			using NpgsqlCommand create = server.CreateCommand($"CREATE DATABASE \"{empty.Database}\"");
			_ = await create.ExecuteNonQueryAsync(_limit.Token).ConfigureAwait(true);
		}

		using TokenStoreHost host = new(empty.ConnectionString, _space, TokenStoreHost.KeyA);

		_ = await Assert.ThrowsAnyAsync<Exception>(() => host.StartAsync(_limit.Token));
	}

	private static OAuth2TokenState State(string value) => new()
	{
		AccessToken = value,
		TokenType = "Bearer",
		ExpiresAt = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero),
		RefreshToken = value + "-refresh",
		ConfiguredRefreshTokenHash = "hash",
	};

	private TokenStoreHost Host(string key, string? previousKey = null, string? space = null) =>
		new(_database.RequireConnectionString(), space ?? _space, key, previousKey);

	private async Task<TokenStoreHost> StartAsync()
	{
		TokenStoreHost host = Host(TokenStoreHost.KeyA);
		await host.StartAsync(_limit.Token).ConfigureAwait(false);
		return host;
	}

	private async Task<OAuth2AccessToken> TokenAsync(TokenStoreHost host, string? rejected = null, string? refreshToken = null)
	{
		OAuth2ClientOptions options = new()
		{
			ClientId = "client",
			ClientSecret = "secret",
			TokenEndpoint = new Uri("https://login.example.com/token"),
			GrantType = refreshToken is null ? OAuth2GrantType.ClientCredentials : OAuth2GrantType.RefreshToken,
			RefreshToken = refreshToken,
		};
		return await host.Tokens.GetAccessTokenAsync("connection:crm", options, _tokenClient, rejected, _limit.Token).ConfigureAwait(true);
	}
}
