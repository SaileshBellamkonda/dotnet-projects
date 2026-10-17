// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The configured maximum lifetime of a sign-in.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test sends each request once.")]
public sealed class SessionLifetimeTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AtTheConfiguredMaximum_AStreamIsCutOffAndTheSignInIsOver()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			[ForwarderTests.Orders(upstream)],
			// Long enough to sign in and open the stream, which count against it.
			options: static options => options.SessionMaximumLifetime = TimeSpan.FromSeconds(8)).ConfigureAwait(true);
		using TestBrowser browser = await ForwarderTests.SignInAsync(host).ConfigureAwait(true);
		using CancellationTokenSource limit = ForwarderTests.Limit();
		using HttpResponseMessage response = await browser.SendAsync(ForwarderTests.StreamRequest(eventStream: true)).ConfigureAwait(true);
		await using Stream body = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(true);
		await ForwarderTests.ReadUntilAsync(body, "first", limit.Token).ConfigureAwait(true);

		string rest = await ForwarderTests.ReadUntilCutOffAsync(body, limit.Token).ConfigureAwait(true);
		using HttpResponseMessage next = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/items")).ConfigureAwait(true);

		Assert.DoesNotContain("second", rest, StringComparison.Ordinal);
		Assert.Equal(HttpStatusCode.Unauthorized, next.StatusCode);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStateThatFails_IsLogged_AndTheNextStateIsStillFollowed()
	{
		const string warning = "The authentication state of a circuit could not be read, so it keeps following the sign-in it knew.";

		// With the default interval of a minute between two checks, only the sign-in itself can turn the circuit anonymous.
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = await ForwarderTests.SignInAsync(host).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;
		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		AuthenticationStateProvider provider = circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
		IHostEnvironmentAuthenticationStateProvider environment = (IHostEnvironmentAuthenticationStateProvider)provider;

		// The change is announced before the call returns, and a task that has already failed is read there and then.
		environment.SetAuthenticationState(Task.FromException<AuthenticationState>(new InvalidOperationException("No state.")));

		Assert.Single(host.Warnings.Entries, static entry => string.Equals(entry, warning, StringComparison.Ordinal));

		environment.SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));
		TaskCompletionSource<Task<AuthenticationState>> changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		provider.AuthenticationStateChanged += state => changed.TrySetResult(state);

		await host.App.Services.GetRequiredService<UiUserSessionStore>().EndByIdAsync(user.FindFirst(UiUserSessionStore.SESSION_CLAIM)!.Value).ConfigureAwait(true);

		Task<AuthenticationState> next = await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotEqual(true, (await next.ConfigureAwait(true)).User.Identity?.IsAuthenticated);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AMaximumLifetimeThatIsNotPositive_StopsTheHost()
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Authentication:Mode", "Development")]);
		builder.AddUiShellServer();
		builder.Services.Configure<UiShellServerOptions>(static options => options.SessionMaximumLifetime = TimeSpan.Zero);
		await using WebApplication app = builder.Build();

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(
			() => app.StartAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains(nameof(UiShellServerOptions), error.Message, StringComparison.Ordinal);
	}
}
