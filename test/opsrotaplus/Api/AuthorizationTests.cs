// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Claims;

using GoldBull.OpsRotaPlus.Api.Client;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Each policy needs its own scope unless the host replaces it, every route refuses a caller without scopes, and a
/// writing request is refused unless the configured claim names the caller, which then is the audit actor.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorizationTests
{
	public static TheoryData<string> Policies => [.. OpsRotaPlusApiPolicyNames.All];

	[Theory]
	[MemberData(nameof(Policies))]
	public async Task APolicy_NeedsASignedInCallerWithItsOwnScope(string policy)
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(true);
		IAuthorizationService authorization = host.Services.GetRequiredService<IAuthorizationService>();
		string otherScopes = string.Join(' ', OpsRotaPlusApiPolicyNames.All.Where(name => name != policy));

		Assert.True((await authorization.AuthorizeAsync(Principal(policy, "Test"), null, policy).ConfigureAwait(true)).Succeeded);
		Assert.True((await authorization.AuthorizeAsync(Principal($"openid {policy}", "Test"), null, policy).ConfigureAwait(true)).Succeeded);
		Assert.False((await authorization.AuthorizeAsync(Principal(otherScopes, "Test"), null, policy).ConfigureAwait(true)).Succeeded);
		Assert.False((await authorization.AuthorizeAsync(Principal(policy, null), null, policy).ConfigureAwait(true)).Succeeded);
	}

	[Fact]
	public async Task APolicy_TheHostAdded_StaysWhicheverCallComesFirst()
	{
		using ApiHost host = await ApiHost.StartAsync(configureBuilder: static builder =>
			builder.Services.AddAuthorizationBuilder().AddPolicy(OpsRotaPlusApiPolicyNames.READ, static policy => policy.RequireClaim("sub"))).ConfigureAwait(true);
		IAuthorizationService authorization = host.Services.GetRequiredService<IAuthorizationService>();
		ClaimsPrincipal withoutScope = new(new ClaimsIdentity([new Claim("sub", "someone")], "Test"));

		Assert.True((await authorization.AuthorizeAsync(withoutScope, null, OpsRotaPlusApiPolicyNames.READ).ConfigureAwait(true)).Succeeded);
		Assert.False((await authorization.AuthorizeAsync(withoutScope, null, OpsRotaPlusApiPolicyNames.MANAGE).ConfigureAwait(true)).Succeeded);
	}

	[Fact]
	public async Task EveryProtectedRoute_AnswersASignedInCallerWithoutScopesWith403_AndAnonymousWith401()
	{
		using ApiHost host = await ApiHost.StartAsync().ConfigureAwait(true);
		List<RouteEndpoint> routes = [.. host.Endpoints().Where(static endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)];
		using HttpClient signedIn = host.Client("someone", string.Empty);
		using HttpClient anonymous = host.Client();

		Assert.NotEmpty(routes);

		foreach (RouteEndpoint route in routes)
		{
			HttpMethod method = new(route.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods[0]);
			string path = ApiHost.FillRoute(route.RoutePattern.RawText!);

			using HttpRequestMessage first = new(method, path);
			using HttpResponseMessage forbidden = await signedIn.SendAsync(first, TestContext.Current.CancellationToken).ConfigureAwait(true);
			using HttpRequestMessage second = new(method, path);
			using HttpResponseMessage unauthorized = await anonymous.SendAsync(second, TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.True(forbidden.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} answered {forbidden.StatusCode} to a caller without scopes.");
			Assert.True(unauthorized.StatusCode == HttpStatusCode.Unauthorized, $"{method} {path} answered {unauthorized.StatusCode} to an anonymous caller.");
		}
	}

	[Fact]
	public async Task AWritingRequest_HasTheClaimOfTheCallerAsAuditActor_AndAReadDoesNot()
	{
		using ApiHost host = await ApiHost.StartAsync(configureApp: MapActorStub).ConfigureAwait(true);
		using HttpClient client = host.Client("alice", "x");

		using HttpResponseMessage write = await client.PostAsync(new Uri("/stub", UriKind.Relative), null, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpResponseMessage read = await client.GetAsync(new Uri("/stub", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("alice", await write.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(string.Empty, await read.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Null(OpsRotaPlusAuditActor.Current);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	[InlineData("a-name-that-is-too-long")]
	public async Task AWritingRequest_WithoutAUsableClaim_IsRefused(string? claim)
	{
		if (claim == "a-name-that-is-too-long")
		{
			claim = new string('a', OpsRotaPlusAuditActor.MaxLength + 1);
		}

		using ApiHost host = await ApiHost.StartAsync(configureApp: MapActorStub).ConfigureAwait(true);
		using HttpClient client = host.Client(claim, "x");

		using HttpResponseMessage write = await client.PostAsync(new Uri("/stub", UriKind.Relative), null, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, write.StatusCode);
	}

	[Fact]
	public async Task TheClaimThatNamesTheCaller_IsAnOption()
	{
		using ApiHost host = await ApiHost.StartAsync(new OpsRotaPlusApiOptions { UserClaimType = "scope" }, configureApp: MapActorStub).ConfigureAwait(true);
		using HttpClient client = host.Client("alice", "bob");

		using HttpResponseMessage write = await client.PostAsync(new Uri("/stub", UriKind.Relative), null, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("bob", await write.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private static void MapActorStub(Microsoft.AspNetCore.Builder.WebApplication app)
	{
		RouteGroupBuilder group = app.MapGroup("/stub").AddEndpointFilter<CallerActorFilter>();
		group.MapGet("/", static () => Results.Text(OpsRotaPlusAuditActor.Current ?? string.Empty));
		group.MapPost("/", static () => Results.Text(OpsRotaPlusAuditActor.Current ?? string.Empty));
	}

	private static ClaimsPrincipal Principal(string scopes, string? authenticationType)
		=> new(new ClaimsIdentity([new Claim("scope", scopes)], authenticationType));
}
