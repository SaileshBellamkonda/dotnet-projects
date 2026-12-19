// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// Two stores over one persistence, standing for two nodes of one host: a sign-in made on one is used, kept, touched and
/// ended on the other.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test disposes its nodes.")]
public sealed class SessionPersistenceTests
{
	private const string ISSUER = "https://identity.test";

	private static readonly DateTimeOffset _start = new(2026, 3, 4, 5, 6, 7, TimeSpan.Zero);

	[Fact]
	public async Task ASignInMadeOnNodeA_IsUsableOnNodeB_WithTheSameTokens()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);

		UiUserSession? onB = await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.NotNull(onB);
		Assert.Equal("refresh-1", onB.CurrentRefreshToken?.ToString());
		Assert.Equal("identity-1", onB.IdentityToken);
		Assert.Equal("access-1", onB.Read(UiUserSessionStore.KeyOf(parameters: null)).AccessToken?.AccessToken.ToString());
	}

	[Fact]
	public async Task ARestart_KeepsTheSignIn()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);

		using Node restarted = cluster.NewNode();

		Assert.NotNull(await restarted.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task EndingOnNodeB_EndsItOnNodeAWithinTheRevalidationInterval_AndRevokesTheRefreshTokenOnce()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);
		UiUserSession onA = (await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true))!;
		UiUserSession onB = (await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true))!;

		await cluster.B.Store.EndAsync(onB).ConfigureAwait(true);
		Assert.False(onA.Ended.IsCancellationRequested);
		cluster.Clock.Advance(TimeSpan.FromMinutes(2));

		Assert.Null(await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.True(onA.Ended.IsCancellationRequested);
		Assert.Equal(["refresh-1"], cluster.Revoked);
	}

	[Fact]
	public async Task AUseOnNodeB_MovesTheIdleExpirySeenByNodeA()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);

		cluster.Clock.Advance(TimeSpan.FromMinutes(5));
		Assert.NotNull(await cluster.B.Store.TryTouchAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		cluster.Clock.Advance(TimeSpan.FromMinutes(2));
		Assert.NotNull(await cluster.B.Store.TryTouchAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		cluster.Clock.Advance(TimeSpan.FromMinutes(5));

		// Twelve minutes after the sign-in, but five after the last use: the idle timeout is ten minutes.
		Assert.NotNull(await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task TheMaximumLifetime_CountsFromTheFirstSignInOnBothNodes()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);

		for (int minute = 0; minute < 3; minute++)
		{
			cluster.Clock.Advance(TimeSpan.FromMinutes(9));
			Assert.NotNull(await cluster.B.Store.TryTouchAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		}

		cluster.Clock.Advance(TimeSpan.FromMinutes(4));

		// 31 minutes after the sign-in, used every nine: the maximum is thirty.
		Assert.Null(await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AFrontChannelSignOutOnNodeB_EndsASignInMadeOnNodeA()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);

		await cluster.B.Store.EndByProviderSessionAsync(ISSUER, "sid-1").ConfigureAwait(true);
		cluster.Clock.Advance(TimeSpan.FromMinutes(2));

		Assert.Null(await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await cluster.Persistence.LoadAsync(user.FindFirst(UiUserSessionStore.SESSION_CLAIM)!.Value, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(["refresh-1"], cluster.Revoked);
	}

	[Fact]
	public async Task EndingByIdentifierOnNodeB_ActsOnASignInOnlyThePersistenceKnows()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);

		await cluster.B.Store.EndByIdAsync(user.FindFirst(UiUserSessionStore.SESSION_CLAIM)!.Value).ConfigureAwait(true);

		Assert.Null(await cluster.Persistence.LoadAsync(user.FindFirst(UiUserSessionStore.SESSION_CLAIM)!.Value, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(["refresh-1"], cluster.Revoked);
	}

	[Fact]
	public async Task ATokenRefreshOnNodeA_ReachesNodeB()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);
		Assert.NotNull(await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));

		await cluster.A.Store.StoreTokenAsync(user, Token("access-2", "refresh-2", expiresInMinutes: 30), ct: TestContext.Current.CancellationToken).ConfigureAwait(true);
		cluster.Clock.Advance(TimeSpan.FromMinutes(2));

		UiUserSession? onB = await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("refresh-2", onB!.CurrentRefreshToken?.ToString());
	}

	[Fact]
	public async Task APersistenceThatThrowsOnSave_LeavesTheSignInWorkingOnItsNode()
	{
		using Cluster cluster = new();
		cluster.Persistence.FailSaves = true;

		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);
		cluster.Clock.Advance(TimeSpan.FromMinutes(2));

		Assert.NotNull(await cluster.A.Store.TryTouchAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.NotNull(await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task APersistenceThatThrowsOnLoad_IsNotFound_AndSignsNobodyOutOfAHealthyNode()
	{
		using Cluster cluster = new();
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);
		cluster.Persistence.FailLoads = true;
		cluster.Clock.Advance(TimeSpan.FromMinutes(2));

		Assert.NotNull(await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task WithoutAPersistence_ASignInIsKnownToItsNodeOnly_AndNothingIsWritten()
	{
		using Cluster cluster = new();
		using Node alone = cluster.NewNode(withPersistence: false);
		ClaimsPrincipal user = await Cluster.SignInAsync(alone).ConfigureAwait(true);

		Assert.NotNull(await alone.Store.TryTouchAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(await cluster.B.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(0, cluster.Persistence.SaveCount);
	}

	[Fact]
	public async Task ARevocationThatFailsUnexpectedly_StillRemovesThePersistedSignIn()
	{
		using Cluster cluster = new() { RevocationFailure = new FormatException("Unexpected answer.") };
		ClaimsPrincipal user = await Cluster.SignInAsync(cluster.A).ConfigureAwait(true);
		UiUserSession onA = (await cluster.A.Store.TryGetAsync(user, TestContext.Current.CancellationToken).ConfigureAwait(true))!;

		await cluster.A.Store.EndAsync(onA).ConfigureAwait(true);

		Assert.Null(await cluster.Persistence.LoadAsync(onA.Id, TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private static UserToken Token(string access, string refresh, int expiresInMinutes) => new()
	{
		AccessToken = AccessToken.Parse(access),
		AccessTokenType = AccessTokenType.Parse("Bearer"),
		ClientId = ClientId.Parse("ui"),
		Expiration = _start.AddMinutes(expiresInMinutes),
		RefreshToken = RefreshToken.Parse(refresh),
		Scope = Scope.Parse("openid profile"),
	};

	private sealed class Cluster : IDisposable
	{
		private readonly List<Node> _nodes = [];

		public Cluster()
		{
			Persistence = new FlakyPersistence(Clock);
			A = NewNode();
			B = NewNode();
		}

		public SettableClock Clock { get; } = new(_start);

		public FlakyPersistence Persistence { get; }

		public Node A { get; }

		public Node B { get; }

		public List<string> Revoked { get; } = [];

		public Exception? RevocationFailure { get; set; }

		public Node NewNode(bool withPersistence = true)
		{
			ServiceCollection services = new();
			services.AddSingleton<IOpenIdConnectUserTokenEndpoint>(new RecordingEndpoint(Revoked, () => RevocationFailure));
			ServiceProvider provider = services.BuildServiceProvider();
			UiShellServerOptions options = new()
			{
				SessionIdleTimeout = TimeSpan.FromMinutes(10),
				SessionMaximumLifetime = TimeSpan.FromMinutes(30),
				SessionRevalidationInterval = TimeSpan.FromMinutes(1),
			};
			UiUserSessionStore store = new(Options.Create(options), Clock, provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<UiUserSessionStore>.Instance, withPersistence ? Persistence : null);
			Node node = new(store, provider);
			_nodes.Add(node);

			return node;
		}

		public static async Task<ClaimsPrincipal> SignInAsync(Node node)
		{
			string id = await node.Store.CreateAsync("user-1", Token("access-1", "refresh-1", expiresInMinutes: 20), "identity-1", (ISSUER, "sid-1"), TestContext.Current.CancellationToken).ConfigureAwait(true);

			return new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "user-1"), new Claim(UiUserSessionStore.SESSION_CLAIM, id)], "test"));
		}

		public void Dispose()
		{
			foreach (Node node in _nodes)
			{
				node.Dispose();
			}
		}
	}

	private sealed class Node(UiUserSessionStore store, ServiceProvider provider) : IDisposable
	{
		public UiUserSessionStore Store { get; } = store;

		public void Dispose()
		{
			Store.Dispose();
			provider.Dispose();
		}
	}

	private sealed class FlakyPersistence(TimeProvider clock) : IUiSessionPersistence
	{
		private readonly MemoryUiSessionPersistence _inner = new(clock);

		public bool FailSaves { get; set; }

		public bool FailLoads { get; set; }

		public int SaveCount => _inner.SaveCount;

		public Task SaveAsync(UiSessionSnapshot snapshot, CancellationToken cancellationToken = default)
			=> FailSaves ? throw new IOException("The cache is down.") : _inner.SaveAsync(snapshot, cancellationToken);

		public Task<UiSessionSnapshot?> LoadAsync(string id, CancellationToken cancellationToken = default)
			=> FailLoads ? throw new IOException("The cache is down.") : _inner.LoadAsync(id, cancellationToken);

		public Task RemoveAsync(string id, CancellationToken cancellationToken = default) => _inner.RemoveAsync(id, cancellationToken);

		public Task<IReadOnlyList<string>> FindByProviderSessionAsync(string issuer, string providerSessionId, CancellationToken cancellationToken = default)
			=> FailLoads ? throw new IOException("The cache is down.") : _inner.FindByProviderSessionAsync(issuer, providerSessionId, cancellationToken);
	}

	private sealed class RecordingEndpoint(List<string> revoked, Func<Exception?> failure) : IOpenIdConnectUserTokenEndpoint
	{
		public Task<TokenResult<UserToken>> RefreshAccessTokenAsync(UserRefreshToken userToken, UserTokenRequestParameters parameters, CancellationToken ct = default)
			=> throw new NotSupportedException();

		public Task RevokeRefreshTokenAsync(UserRefreshToken userToken, UserTokenRequestParameters parameters, CancellationToken ct = default)
		{
			if (failure() is { } exception)
			{
				return Task.FromException(exception);
			}

			lock (revoked)
			{
				revoked.Add(userToken.RefreshToken.ToString());
			}

			return Task.CompletedTask;
		}
	}
}
