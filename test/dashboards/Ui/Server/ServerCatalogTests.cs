// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Dashboards.Ui.Server.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServerCatalogTests
{
	[Fact]
	[Trait("Case", "TC-SECURITY-005")]
	public async Task Principal_ShouldBeTheSubjectAndTheIssuerOfItsClaim()
	{
		DashboardPrincipal? principal = await PrincipalOfAsync(
			new Claim("sub", "ada", ClaimValueTypes.String, "https://idp.test"),
			new Claim("role", "operators"),
			new Claim("role", "admins"));

		Assert.NotNull(principal);
		Assert.Equal(("https://idp.test", "ada"), (principal.Issuer, principal.Subject));
		Assert.Equal(["operators", "admins"], principal.Roles);
		Assert.True(principal.IsAdministrator);
	}

	[Theory]
	[Trait("Case", "TC-SECURITY-005")]
	[InlineData("sub", "OpenIdConnect")]
	[InlineData("name", "https://idp.test")]
	public async Task Principal_ShouldBeNobodyWithoutASubjectOfAnIdentityProvider(string type, string issuer)
	{
		Assert.Null(await PrincipalOfAsync(new Claim(type, "ada", ClaimValueTypes.String, issuer)));
	}

	[Fact]
	[Trait("Case", "TC-SECURITY-005")]
	public async Task Principal_ShouldBeNobodyWithoutASignIn()
	{
		Assert.Null(await PrincipalOfAsync(authenticated: false, new Claim("sub", "ada", ClaimValueTypes.String, "https://idp.test")));
	}

	[Fact]
	[Trait("Case", "TC-HOST-004")]
	public async Task Catalog_ShouldActForTheSignedInUserWithoutAnyIssuerSetting()
	{
		await using DashboardTestHost host = await DashboardTestHost.StartAsync();
		await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
		scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
		{
			User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada", ClaimValueTypes.String, DashboardTestHost.ISSUER)], "test")),
		};
		IDashboardCatalog catalog = scope.ServiceProvider.GetRequiredService<IDashboardCatalog>();

		DashboardResult<Dashboard> created = await catalog.CreateAsync(
			new DashboardDefinition { SchemaVersion = 1, Title = "Mine" },
			Xunit.TestContext.Current.CancellationToken);

		Assert.True(created.Value?.Summary.IsOwner);
	}

	[Fact]
	[Trait("Case", "TC-HOST-005")]
	public async Task MissingStore_ShouldStopTheHostAndNameTheCall()
	{
		await using WebApplication app = DashboardTestHost.CreateBuilder(store: false).Build();

		InvalidOperationException problem = await Assert.ThrowsAsync<InvalidOperationException>(
			() => app.StartAsync(Xunit.TestContext.Current.CancellationToken));

		Assert.Contains("AddPostgreSqlDashboardStore", problem.Message, StringComparison.Ordinal);
	}

	private static Task<DashboardPrincipal?> PrincipalOfAsync(params Claim[] claims) => PrincipalOfAsync(authenticated: true, claims);

	private static async Task<DashboardPrincipal?> PrincipalOfAsync(bool authenticated, params Claim[] claims)
	{
		WebApplicationBuilder builder = DashboardTestHost.CreateBuilder();
		builder.Services.Configure<DashboardOptions>(static _ => { });
		await using WebApplication app = builder.Build();
		await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
		scope.ServiceProvider.GetRequiredService<DashboardOptions>().AdministratorRole = "admins";
		scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
		{
			User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null, "sub", "role")),
		};

		return await scope.ServiceProvider.GetRequiredService<IDashboardPrincipalProvider>()
			.GetPrincipalAsync(Xunit.TestContext.Current.CancellationToken);
	}
}
