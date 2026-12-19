// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Claims;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The OpenID Connect sign-in against a real identity provider: the code flow, the return address, signing out, and the
/// tokens in a later request and in a circuit.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The request owns its content and the test disposes the request.")]
public sealed partial class SignInTests
{
	private const string SIGN_IN = "/authentication/login?returnUrl=%2Ftest%2Fwhoami";

	private static readonly UiDownstreamApi _api = new("orders") { ServerBaseAddress = new Uri("http://127.0.0.1:1/api/"), Scopes = ["orders.read"] };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCodeFlow_SignsTheUserInWithNameAndRoles()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		host.IdentityProvider.DisplayName = "Alice";
		host.IdentityProvider.Roles = ["operator", "admin"];
		using TestBrowser browser = host.CreateBrowser();

		(HttpStatusCode status, string body, List<Uri> visited) = await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Equal("Alice", body);
		Assert.Contains(visited, static address => address.AbsolutePath == "/connect/authorize");
		Assert.Contains("offline_access", Uri.UnescapeDataString(visited.Single(static address => address.AbsolutePath == "/connect/authorize").Query), StringComparison.Ordinal);
		Assert.True(host.LastUser!.IsInRole("admin"));
		Assert.True(host.LastUser.IsInRole("operator"));
		Assert.DoesNotContain(host.LastUser.Claims, static claim => claim.Type is "access_token" or "refresh_token");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignIn_RequestsTheScopesOfTheRegisteredApis()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(_, _, List<Uri> visited) = await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		string query = Uri.UnescapeDataString(visited.Single(static address => address.AbsolutePath == "/connect/authorize").Query.Replace('+', ' '));
		Assert.Contains("orders.read", query, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("https%3A%2F%2Fevil.test%2F")]
	[InlineData("%2F%2Fevil.test%2Fpath")]
	[InlineData("%2F%5Cevil.test")]
	[InlineData("%252F%252Fevil.test")]
	[InlineData("javascript%3Aalert(1)")]
	[InlineData("%2F%252Fevil.test")]
	[InlineData("evil.test")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would; a System.Uri would normalize away what is under test.")]
	public async Task AReturnAddressOutsideTheApplication_IsReplacedByTheStartPage(string returnUrl)
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(_, _, List<Uri> visited) = await browser.NavigateAsync($"/authentication/login?returnUrl={returnUrl}").ConfigureAwait(true);

		Assert.DoesNotContain(visited, static address => address.Host.Contains("evil", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(visited, static address => address.Scheme == "javascript");
		// The last address of the application is its start page.
		Uri last = visited.Last(static address => address.Host == "app.test");
		Assert.Equal("/", last.AbsolutePath);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InACircuit_ATokenIsRefreshedWithoutAnHttpRequest()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, host.LastUser!);
		IApiCredentialProvider credentials = circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>();

		ApiCredentialResult first = await credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiCredentialResult second = await credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// The tokens last half a minute, less than the margin of a refresh, so each call gets a new one.
		Assert.False(first.SignInRequired);
		Assert.StartsWith("Bearer ", first.Credential!.HeaderValue, StringComparison.Ordinal);
		Assert.NotEqual(first.Credential.HeaderValue, second.Credential!.HeaderValue);
		Assert.Equal(2, host.IdentityProvider.RefreshCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ConcurrentCallsOfOneSignIn_NeverPresentARotatedRefreshTokenAgain()
	{
		UiDownstreamApi reports = new("reports") { ServerBaseAddress = new Uri("http://127.0.0.1:1/reports/"), Scopes = ["reports.read"] };
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api, reports]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, host.LastUser!);
		IApiCredentialProvider credentials = circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>();

		ApiCredentialResult[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(index
			=> credentials.GetCredentialAsync(index % 2 == 0 ? _api : reports, TestContext.Current.CancellationToken).AsTask())).ConfigureAwait(true);

		// The identity provider revokes the whole sign-in when a rotated token comes back.
		Assert.All(results, static result => Assert.False(result.SignInRequired));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallThatWaitedWhileTheSignInEnded_GetsNoToken()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, host.LastUser!);
		IApiCredentialProvider credentials = circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>();
		// From here on the sign-in holds an access token of the API that is still valid.
		ApiCredentialResult before = await credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.False(before.SignInRequired);

		UiUserSessionStore sessions = host.App.Services.GetRequiredService<UiUserSessionStore>();
		UiUserSession? session = await sessions.TryGetAsync(host.LastUser!, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(session);
		// As while another call of the same sign-in has its turn, during which the sign-in ends.
		await session.RefreshGate.WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Task<ApiCredentialResult> waiting = credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).AsTask();
		sessions.Remove(session);
		session.RefreshGate.Release();

		Assert.True((await waiting.ConfigureAwait(true)).SignInRequired);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AfterSigningOutElsewhere_AnOpenCircuitTurnsAnonymous()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			options: static options => options.SessionRevalidationInterval = TimeSpan.FromMilliseconds(100)).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		AuthenticationStateProvider provider = circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
		TaskCompletionSource<ClaimsPrincipal> changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Authenticate(circuit, host.LastUser!);
		provider.AuthenticationStateChanged += state => _ = ReportAsync(state, changed);

		await SignOutAsync(browser).ConfigureAwait(true);

		ClaimsPrincipal user = await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotEqual(true, user.Identity?.IsAuthenticated);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignOutConfirmation_IsNotCachedAndLogsNoWarning()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);
		int before = host.Warnings.Entries.Count;

		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"{SignInTestHost.ORIGIN}/authentication/logout"));
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(response.Headers.CacheControl?.NoStore);
		Assert.Empty(host.Warnings.Entries.Skip(before));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningOutWithoutAnAntiForgeryToken_IsRefused()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"{SignInTestHost.ORIGIN}/authentication/logout"))
		{
			Content = new FormUrlEncodedContent([]),
		};
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		(_, string body, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.NotEqual("anonymous", body);
		Assert.Equal(0, host.IdentityProvider.RevocationCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningOut_RevokesTheRefreshTokenAndEndsTheSessionAtTheIdentityProvider()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		List<Uri> visited = await SignOutAsync(browser).ConfigureAwait(true);

		Assert.Contains(visited, static address => address.AbsolutePath == "/connect/endsession");
		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.NotEmpty(Assert.Single(host.IdentityProvider.EndSessionHints));
		(_, string body, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.Equal("anonymous", body);

		// Nor does anything that still holds the principal get a token.
		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, user);
		ApiCredentialResult credential = await circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>()
			.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.True(credential.SignInRequired);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheSignInEnds_AnOpenCircuitTurnsAnonymousAtOnce()
	{
		// With the default interval of a minute between two checks.
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		AuthenticationStateProvider provider = circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
		TaskCompletionSource<ClaimsPrincipal> changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Authenticate(circuit, host.LastUser!);
		provider.AuthenticationStateChanged += state => _ = ReportAsync(state, changed);

		await SignOutAsync(browser).ConfigureAwait(true);

		ClaimsPrincipal user = await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotEqual(true, user.Identity?.IsAuthenticated);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningInAgain_EndsTheEarlierSignInAndRevokesItsRefreshToken()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal earlier = host.LastUser!;

		(_, string whoami, _) = await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);

		Assert.NotEqual("anonymous", whoami);
		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.True(await RequiresSignInAsync(host, earlier).ConfigureAwait(true));
		Assert.False(await RequiresSignInAsync(host, host.LastUser!).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASignInOlderThanTheMaximumLifetime_MustSignInAgainHoweverActiveItWas()
	{
		ShiftedClock clock = new();
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api], accessTokenLifetime: TimeSpan.FromDays(1), clock: clock).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		clock.Advance(TimeSpan.FromHours(5));
		// A request that renews the cookie, and a call of a circuit.
		(_, string halfway, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.NotEqual("anonymous", halfway);
		Assert.False(await RequiresSignInAsync(host, user).ConfigureAwait(true));

		// Nine hours after signing in, past the default of eight; the last use is four hours old, within the idle timeout.
		clock.Advance(TimeSpan.FromHours(4));

		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
		(_, string after, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.Equal("anonymous", after);

		// Revoked without anybody waiting for it.
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		while (host.IdentityProvider.RevocationCount == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheHostSignsTheUserOutItself_TheSignInEnds()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		await browser.NavigateAsync("/test/sign-out").ConfigureAwait(true);

		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFrontChannelSignOutThatCarriesTheCookie_EndsTheSignIn()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		await browser.NavigateAsync("/signout-oidc").ConfigureAwait(true);

		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFrontChannelSignOutWithoutACookie_EndsOnlyTheSignInOfTheNamedProviderSession()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		host.IdentityProvider.SessionId = "provider-session";
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;
		// As a frame of an identity provider on another site, which sends none of the application's cookies.
		using TestBrowser frame = host.CreateBrowser();

		await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Flocal-test-idp&sid=another-session").ConfigureAwait(true);
		await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Fanother-idp&sid=provider-session").ConfigureAwait(true);
		bool endedByOthers = await RequiresSignInAsync(host, user).ConfigureAwait(true);
		await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Flocal-test-idp&sid=provider-session").ConfigureAwait(true);

		Assert.False(endedByOthers);
		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
		Assert.Equal(1, host.IdentityProvider.RevocationCount);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFrontChannelSignOutThatTheSessionStoreCannotComplete_IsNotAnsweredWithSuccess(bool failFind, bool failRemove)
	{
		FailingPersistence persistence = new();
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api], services: services => services.AddSingleton<IUiSessionPersistence>(persistence)).ConfigureAwait(true);
		host.IdentityProvider.SessionId = "provider-session";
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		using TestBrowser frame = host.CreateBrowser();
		persistence.FailFind = failFind;
		persistence.FailRemove = failRemove;

		(HttpStatusCode status, _, _) = await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Flocal-test-idp&sid=provider-session").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFrontChannelSignOutAnsweredWith503_StillClearsTheSignInCookie()
	{
		FailingPersistence persistence = new();
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api], services: services => services.AddSingleton<IUiSessionPersistence>(persistence)).ConfigureAwait(true);
		host.IdentityProvider.SessionId = "provider-session";
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		persistence.FailFind = true;
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri(SignInTestHost.ORIGIN + "/signout-oidc?iss=https%3A%2F%2Flocal-test-idp&sid=provider-session"));

		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Contains(response.Headers.GetValues("Set-Cookie"), static cookie =>
			cookie.StartsWith(".AspNetCore.Cookies=;", StringComparison.Ordinal) && cookie.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
	}

	private sealed class FailingPersistence : IUiSessionPersistence
	{
		private readonly MemoryUiSessionPersistence _inner = new(TimeProvider.System);

		public bool FailFind { get; set; }

		public bool FailRemove { get; set; }

		public Task SaveAsync(UiSessionSnapshot snapshot, CancellationToken cancellationToken = default) => _inner.SaveAsync(snapshot, cancellationToken);

		public Task<UiSessionSnapshot?> LoadAsync(string id, CancellationToken cancellationToken = default) => _inner.LoadAsync(id, cancellationToken);

		public Task RemoveAsync(string id, CancellationToken cancellationToken = default)
			=> FailRemove ? throw new IOException("The cache is down.") : _inner.RemoveAsync(id, cancellationToken);

		public Task<IReadOnlyList<string>> FindByProviderSessionAsync(string issuer, string providerSessionId, CancellationToken cancellationToken = default)
			=> FailFind ? throw new IOException("The cache is down.") : _inner.FindByProviderSessionAsync(issuer, providerSessionId, cancellationToken);
	}

	internal static async Task<List<Uri>> SignOutAsync(TestBrowser browser)
	{
		(HttpStatusCode status, string page, _) = await browser.NavigateAsync("/authentication/logout").ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, status);
		Match field = Regex.Match(page, "<input type=\"hidden\" name=\"(?<name>[^\"]+)\" value=\"(?<value>[^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(5));
		Assert.True(field.Success, page);

		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"{SignInTestHost.ORIGIN}/authentication/logout"))
		{
			Content = new FormUrlEncodedContent(
			[
				new KeyValuePair<string?, string?>(WebUtility.HtmlDecode(field.Groups["name"].Value), WebUtility.HtmlDecode(field.Groups["value"].Value)),
			]),
		};
		(HttpResponseMessage response, List<Uri> visited) = await browser.FollowAsync(request).ConfigureAwait(true);
		response.Dispose();

		return visited;
	}

	// Whether a circuit that still holds this principal gets no token any more.
	private static async Task<bool> RequiresSignInAsync(SignInTestHost host, ClaimsPrincipal user)
	{
		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, user);
		ApiCredentialResult credential = await circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>()
			.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);

		return credential.SignInRequired;
	}

	private static void Authenticate(AsyncServiceScope circuit, ClaimsPrincipal user)
		=> ((IHostEnvironmentAuthenticationStateProvider)circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>())
			.SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));

	private static async Task ReportAsync(Task<AuthenticationState> state, TaskCompletionSource<ClaimsPrincipal> changed)
		=> changed.TrySetResult((await state.ConfigureAwait(true)).User);
}
