// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using GoldBull.LogMgmt.Api.Client;
using GoldBull.LogMgmt.Samples.Database;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.Extensions.DependencyInjection;

using LogPageResponse = GoldBull.LogMgmt.Api.Client.LogPageResponse;
using LogSearchRequest = GoldBull.LogMgmt.Api.Client.LogSearchRequest;

namespace GoldBull.LogMgmt.SearchPortal;

/// <summary>What each user of the portal gets, by the routes and by the client of the screens, and what is audited.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SearchPortalTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static LogSearchRequest LastHour => new() { From = DateTimeOffset.UtcNow.AddHours(-1), To = DateTimeOffset.UtcNow.AddMinutes(1) };

	[Fact]
	[Trait("Category", "Docker")]
	public async Task TwoUsersSeeDifferentThings_AndBothSearchesAreAudited()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(Token);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		using StringWriter output = new(CultureInfo.InvariantCulture);
		await using PortalHost host = await PortalHost.StartAsync(
			["--environment", "Development", "--urls", "http://127.0.0.1:0", "--Sample:PostgreSql:ConnectionString="], output, Token);
		using HttpClient alice = await SignInAsync(host, "alice");
		using HttpClient bob = await SignInAsync(host, "bob");

		LogPageResponse all = await SearchAsync(alice);
		LogPageResponse shop = await SearchAsync(bob);

		Assert.Equal(3, all.Entries.Count);
		Assert.Contains(all.Entries, static entry => entry.Exception is not null);
		Assert.Equal(2, shop.Entries.Count);
		Assert.All(shop.Entries, static entry =>
		{
			Assert.Equal(PortalUsers.Shop, entry.ApplicationId);
			Assert.Null(entry.Exception);
		});

		List<PortalAudit> audits = (await alice.GetFromJsonAsync<List<PortalAudit>>(new Uri("sample/audit", UriKind.Relative), Token))!;
		Assert.Equal([("bob", 2), ("alice", 3)], audits.Select(static audit => (audit.Actor, audit.RowCount)));
		using HttpResponseMessage refused = await bob.GetAsync(new Uri("sample/audit", UriKind.Relative), Token);
		Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

		// The page of the screen, and the call that it makes with the credential of the signed-in user.
		string page = await alice.GetStringAsync(new Uri("logs", UriKind.Relative), Token);
		Assert.Contains("Log search", page, StringComparison.Ordinal);
		await using AsyncServiceScope circuit = host.Application.Services.CreateAsyncScope();
		((ServerAuthenticationStateProvider)circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>())
			.SetAuthenticationState(Task.FromResult(new AuthenticationState(PortalUsers.Principal("bob", "test"))));
		using Refit.ApiResponse<LogPageResponse> screen = (Refit.ApiResponse<LogPageResponse>)await circuit.ServiceProvider
			.GetRequiredService<ILogSearchApiClient>().SearchAsync(LastHour, Token);
		Assert.Equal(2, screen.Content!.Entries.Count);
	}

	[Fact]
	public async Task OutsideDevelopmentOrOffThisMachine_ItDoesNotStart()
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);

		await Assert.ThrowsAsync<SampleStartupException>(
			() => PortalHost.StartAsync(["--environment", "Production", "--urls", "http://127.0.0.1:0"], output, Token));
		await Assert.ThrowsAsync<SampleStartupException>(
			() => PortalHost.StartAsync(["--environment", "Development", "--urls", "http://0.0.0.0:0"], output, Token));
	}

	private static async Task<HttpClient> SignInAsync(PortalHost host, string user)
	{
		HttpClient client = new() { BaseAddress = host.Address };
		using HttpResponseMessage response = await client.PostAsync(new Uri($"sample/sign-in?user={user}", UriKind.Relative), content: null, Token);

		return client;
	}

	private static async Task<LogPageResponse> SearchAsync(HttpClient client)
	{
		using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri("logmgmt/v1/logs/search", UriKind.Relative), LastHour, Token);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		return (await response.Content.ReadFromJsonAsync<LogPageResponse>(Token))!;
	}
}
