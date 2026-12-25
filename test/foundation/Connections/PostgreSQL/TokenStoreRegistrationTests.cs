// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Tests which store a host ends up with and when it does not start. No database is needed.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenStoreRegistrationTests : IDisposable
{
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TokenStoreRegistrationTests() => _limit.CancelAfter(TimeSpan.FromSeconds(30));

	public void Dispose() => _limit.Dispose();

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheDatabaseStore_WinsInEitherOrder(bool othersFirst)
	{
		static void Others(IServiceCollection services)
		{
			_ = services.AddOAuth2AccessTokenProvider();
			_ = services.AddHttpClient("api").AddOAuth2TokenHandler("OAuth2:Client");
		}

		// The host registers the connections between the two
		using TokenStoreHost host = new(TokenStoreHost.NO_DATABASE, "tests", TokenStoreHost.KeyA, before: othersFirst ? Others : null, after: othersFirst ? null : Others);

		Assert.IsType<PostgreSqlOAuth2TokenStore>(host.Store);
	}

	[Theory]
	[InlineData("", "key")]
	[InlineData("tests", "")]
	[InlineData("tests", "c2hvcnQ=")]
	[InlineData("tests", "not base64")]
	[InlineData("tests", "key")]
	public async Task TheHost_DoesNotStartWithAStoreThatCannotBeUsed(string space, string key)
	{
		// The last case has good settings and no database
		using TokenStoreHost host = new(TokenStoreHost.NO_DATABASE, space, key == "key" ? TokenStoreHost.KeyA : key);

		_ = await Assert.ThrowsAnyAsync<Exception>(() => host.StartAsync(_limit.Token));
	}

	[Fact]
	public async Task TheHost_DoesNotStartWhenAnotherStoreIsRegisteredAfterwards()
	{
		using TokenStoreHost host = new(
			TokenStoreHost.NO_DATABASE, "tests", TokenStoreHost.KeyA, after: static services => services.AddSingleton<IOAuth2TokenStore, OtherStore>());

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => host.StartAsync(_limit.Token));

		Assert.Contains(nameof(IOAuth2TokenStore), exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ASecondRegistration_WithOtherOptions_Fails()
	{
		ServiceCollection services = new();
		_ = services.AddPostgreSqlOAuth2TokenStore(static options => options.Namespace = "one");

		_ = Assert.Throws<InvalidOperationException>(() => services.AddPostgreSqlOAuth2TokenStore(static options => options.Namespace = "two"));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class OtherStore : IOAuth2TokenStore
	{
		public ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default) => ValueTask.FromResult<OAuth2TokenState?>(null);

		public ValueTask<OAuth2TokenState> UpdateAsync(
			string key,
			Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update,
			CancellationToken cancellationToken = default) => update(null, cancellationToken);
	}
}
