// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The call that switches a host to the distributed store of sign-ins: what it registers, in which order it works, and what it
/// says when the cache cannot be shared.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test disposes the application.")]
public sealed class SessionRegistrationTests
{
	[Fact]
	public async Task WithoutTheCall_TheStoreHasNoPersistence_AndNothingIsWrittenToARegisteredCache()
	{
		CountingCache cache = new();
		WebApplicationBuilder builder = Builder();
		builder.Services.AddSingleton<IDistributedCache>(cache);
		builder.AddUiShellServer();
		await using WebApplication app = builder.Build();
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		await app.Services.GetRequiredService<UiUserSessionStore>().CreateAsync("user-1", Token(), identityToken: null, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(app.Services.GetService<IUiSessionPersistence>());
		Assert.Equal(0, cache.Writes);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task WithTheCall_InEitherOrder_TheSignInsAreKeptInTheDistributedCache(bool callFirst)
	{
		CountingCache cache = new();
		WebApplicationBuilder builder = Builder();
		builder.Services.AddSingleton<IDistributedCache>(cache);

		if (callFirst)
		{
			builder.Services.AddUiShellServerDistributedSessions();
			builder.AddUiShellServer();
		}
		else
		{
			builder.AddUiShellServer();
			builder.Services.AddUiShellServerDistributedSessions();
		}

		await using WebApplication app = builder.Build();
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		string id = await app.Services.GetRequiredService<UiUserSessionStore>().CreateAsync("user-1", Token(), identityToken: null, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.IsType<DistributedCacheUiSessionPersistence>(app.Services.GetRequiredService<IUiSessionPersistence>());
		Assert.True(cache.Writes > 0);
		Assert.NotNull(await app.Services.GetRequiredService<IUiSessionPersistence>().LoadAsync(id, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AMemoryDistributedCache_IsWarnedAboutOnce()
	{
		WarningLog warnings = new();
		WebApplicationBuilder builder = Builder();
		builder.Logging.AddProvider(warnings);
		builder.Services.AddDistributedMemoryCache();
		builder.AddUiShellServer();
		builder.Services.AddUiShellServerDistributedSessions();
		await using WebApplication app = builder.Build();

		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Single(warnings.Entries, static entry => entry.Contains("shared only inside this process", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ACacheOfAnotherKind_IsNotWarnedAbout()
	{
		WarningLog warnings = new();
		WebApplicationBuilder builder = Builder();
		builder.Logging.AddProvider(warnings);
		builder.Services.AddSingleton<IDistributedCache>(new CountingCache());
		builder.AddUiShellServer();
		builder.Services.AddUiShellServerDistributedSessions();
		await using WebApplication app = builder.Build();

		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.DoesNotContain(warnings.Entries, static entry => entry.Contains("shared only inside this process", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ACustomPersistenceRegisteredFirst_Wins()
	{
		MemoryUiSessionPersistence custom = new(TimeProvider.System);
		WebApplicationBuilder builder = Builder();
		builder.Services.AddSingleton<IUiSessionPersistence>(custom);
		builder.Services.AddDistributedMemoryCache();
		builder.AddUiShellServer();
		builder.Services.AddUiShellServerDistributedSessions();
		await using WebApplication app = builder.Build();
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		string id = await app.Services.GetRequiredService<UiUserSessionStore>().CreateAsync("user-1", Token(), identityToken: null, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Same(custom, app.Services.GetRequiredService<IUiSessionPersistence>());
		Assert.NotNull(await custom.LoadAsync(id, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task WithoutADistributedCache_TheHostDoesNotStart_AndSaysWhy()
	{
		WebApplicationBuilder builder = Builder();
		builder.AddUiShellServer();
		builder.Services.AddUiShellServerDistributedSessions();
		await using WebApplication app = builder.Build();

		InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => app.StartAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains(nameof(IDistributedCache), error.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheCall_RejectsNoCollection()
		=> Assert.Throws<ArgumentNullException>(static () => UiShellServerSessionExtensions.AddUiShellServerDistributedSessions(null!));

	private static WebApplicationBuilder Builder()
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["Authentication:Mode"] = "Development" });

		return builder;
	}

	private static UserToken Token() => new()
	{
		AccessToken = AccessToken.Parse("access"),
		AccessTokenType = AccessTokenType.Parse("Bearer"),
		ClientId = ClientId.Parse("ui"),
		Expiration = DateTimeOffset.UtcNow.AddMinutes(5),
		RefreshToken = RefreshToken.Parse("refresh"),
		Scope = Scope.Parse("openid"),
	};

	private sealed class CountingCache : IDistributedCache
	{
		private readonly ConcurrentDictionary<string, byte[]> _values = new(StringComparer.Ordinal);
		private int _writes;

		public int Writes => Volatile.Read(ref _writes);

		public byte[]? Get(string key) => _values.GetValueOrDefault(key);

		public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Task.FromResult(Get(key));

		public void Set(string key, byte[] value, DistributedCacheEntryOptions options)
		{
			Interlocked.Increment(ref _writes);
			_values[key] = value;
		}

		public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
		{
			Set(key, value, options);
			return Task.CompletedTask;
		}

		public void Refresh(string key)
		{
			// Entries do not slide.
		}

		public Task RefreshAsync(string key, CancellationToken token = default) => Task.CompletedTask;

		public void Remove(string key) => _values.TryRemove(key, out _);

		public Task RemoveAsync(string key, CancellationToken token = default)
		{
			Remove(key);
			return Task.CompletedTask;
		}
	}
}
