// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui;

/// <summary>
/// Covers the browser half of a host that signs users in on the server: where API calls go, what they carry, and how a
/// refused call is reported.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The factory or the test owns what it creates.")]
public sealed class UiBrowserSignInTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ApiCalls_GoToTheForwarderWithItsHeaderAndNoToken(bool signInAddedFirst)
	{
		using AnsweringHandler network = new(HttpStatusCode.OK);
		using ServiceProvider provider = Browser(network, signInAddedFirst);
		using IServiceScope scope = provider.CreateScope();

		await GetAsync(scope, new Uri("items?take=5", UriKind.Relative)).ConfigureAwait(true);

		(string? target, string? antiForgery, string? authorization) = Assert.Single(network.Requests);
		Assert.Equal("https://app.test/ops/_api/orders/items?take=5", target);
		Assert.Equal(UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE, antiForgery);
		Assert.Null(authorization);
		Assert.False(scope.ServiceProvider.GetRequiredService<UiSessionState>().SignInRequired);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusedCall_AsksOnceToSignInAgain()
	{
		using AnsweringHandler network = new(HttpStatusCode.Unauthorized);
		using ServiceProvider provider = Browser(network, signInAddedFirst: true);
		using IServiceScope scope = provider.CreateScope();
		UiSessionState session = scope.ServiceProvider.GetRequiredService<UiSessionState>();
		int changes = 0;
		session.Changed += (_, _) => changes++;

		await GetAsync(scope, new Uri("items", UriKind.Relative)).ConfigureAwait(true);
		await GetAsync(scope, new Uri("items", UriKind.Relative)).ConfigureAwait(true);

		Assert.True(session.SignInRequired);
		Assert.Equal(1, changes);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefusalFromElsewhere_SaysNothingAboutTheSignIn()
	{
		using AnsweringHandler network = new(HttpStatusCode.Unauthorized);
		using ServiceProvider provider = Browser(network, signInAddedFirst: true);
		using IServiceScope scope = provider.CreateScope();

		await GetAsync(scope, new Uri("https://elsewhere.test/items")).ConfigureAwait(true);

		(_, string? antiForgery, _) = Assert.Single(network.Requests);
		Assert.Null(antiForgery);
		Assert.False(scope.ServiceProvider.GetRequiredService<UiSessionState>().SignInRequired);
	}

	[Theory]
	[InlineData("/ops/orders?state=open", "%2Fops%2Forders%3Fstate%3Dopen")]
	[InlineData("//evil.test/", "%2Fops%2F")]
	[InlineData("https://evil.test/", "%2Fops%2F")]
	[InlineData(null, "%2Fops%2F")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The method under test takes untrusted text.")]
	public async Task SigningIn_LeavesTheApplicationForTheHostsSignInWithALocalReturnAddress(string? returnUrl, string expected)
	{
		using AnsweringHandler network = new(HttpStatusCode.OK);
		using ServiceProvider provider = Browser(network, signInAddedFirst: true);
		using IServiceScope scope = provider.CreateScope();
		RecordingNavigationManager navigation = (RecordingNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>();

		await scope.ServiceProvider.GetRequiredService<IUiSignInActions>().SignInAsync(returnUrl, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(($"authentication/login?returnUrl={expected}", true), Assert.Single(navigation.Navigations));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningOut_LeavesTheApplicationForTheHostsConfirmation()
	{
		using AnsweringHandler network = new(HttpStatusCode.OK);
		using ServiceProvider provider = Browser(network, signInAddedFirst: true);
		using IServiceScope scope = provider.CreateScope();
		RecordingNavigationManager navigation = (RecordingNavigationManager)scope.ServiceProvider.GetRequiredService<NavigationManager>();

		await scope.ServiceProvider.GetRequiredService<IUiSignInActions>().SignOutAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(("authentication/logout", true), Assert.Single(navigation.Navigations));
	}

	private static ServiceProvider Browser(AnsweringHandler network, bool signInAddedFirst)
	{
		ServiceCollection services = new();
		services.AddSingleton<NavigationManager>(new RecordingNavigationManager());

		if (signInAddedFirst)
		{
			services.AddUiBrowserSignIn();
		}

		services
			.AddUiApiClient(
				new UiDownstreamApi("orders") { ServerBaseAddress = new Uri("https://orders.internal/api/") },
				static (http, _) => new OrdersClient(http))
			.ConfigurePrimaryHttpMessageHandler(() => network);

		if (!signInAddedFirst)
		{
			services.AddUiBrowserSignIn();
		}

		return services.BuildServiceProvider(validateScopes: true);
	}

	private static async Task GetAsync(IServiceScope scope, Uri target)
	{
		HttpClient http = scope.ServiceProvider.GetRequiredService<OrdersClient>().Http;
		using HttpResponseMessage response = await http.GetAsync(target, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	private sealed class OrdersClient(HttpClient http)
	{
		public HttpClient Http { get; } = http;
	}

	private sealed class RecordingNavigationManager : NavigationManager
	{
		public RecordingNavigationManager() => Initialize("https://app.test/ops/", "https://app.test/ops/orders");

		public List<(string Uri, bool ForceLoad)> Navigations { get; } = [];

		// The overload that NavigateTo calls when the history entry is not replaced.
		protected override void NavigateToCore(string uri, bool forceLoad) => Navigations.Add((uri, forceLoad));
	}

	private sealed class AnsweringHandler(HttpStatusCode status) : HttpMessageHandler
	{
		public List<(string? Target, string? AntiForgery, string? Authorization)> Requests { get; } = [];

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests.Add((
				request.RequestUri?.AbsoluteUri,
				request.Headers.TryGetValues(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, out IEnumerable<string>? values) ? string.Join(',', values) : null,
				request.Headers.Authorization?.ToString()));

			return Task.FromResult(new HttpResponseMessage(status) { RequestMessage = request });
		}
	}
}
