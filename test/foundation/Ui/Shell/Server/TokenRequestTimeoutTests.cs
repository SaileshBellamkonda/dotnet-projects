// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Duende.AccessTokenManagement;
using Duende.AccessTokenManagement.OpenIdConnect;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// An identity provider that does not answer in time: the forwarder says so with a status code instead of failing the request.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test sends each request once.")]
public sealed class TokenRequestTimeoutTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallWhoseTokenRequestTimesOut_IsAnsweredWithServiceUnavailable()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			[ForwarderTests.Orders(upstream)],
			options: static options => options.TokenRequestTimeout = TimeSpan.FromMilliseconds(50),
			services: static services => services.AddSingleton<IUserTokenManager, StalledTokenManager>()).ConfigureAwait(true);
		using TestBrowser browser = await ForwarderTests.SignInAsync(host).ConfigureAwait(true);

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/items")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
		Assert.Empty(upstream.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATokenRequestTimeoutThatIsNotPositive_StopsTheHost()
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(Environments.Development);
		builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Authentication:Mode", "Development")]);
		builder.AddUiShellServer();
		builder.Services.Configure<UiShellServerOptions>(static options => options.TokenRequestTimeout = TimeSpan.Zero);
		await using WebApplication app = builder.Build();

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(
			() => app.StartAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains(nameof(UiShellServerOptions), error.Message, StringComparison.Ordinal);
	}

	/// <summary>A token manager whose identity provider never answers; it ends only when it is cancelled.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container.")]
	private sealed class StalledTokenManager : IUserTokenManager
	{
		/// <inheritdoc/>
		public async Task<TokenResult<UserToken>> GetAccessTokenAsync(ClaimsPrincipal user, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
		{
			await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);

			return TokenResult.Failure("never");
		}

		/// <inheritdoc/>
		public Task RevokeRefreshTokenAsync(ClaimsPrincipal user, UserTokenRequestParameters? parameters = null, CancellationToken ct = default)
			=> Task.CompletedTask;
	}
}
