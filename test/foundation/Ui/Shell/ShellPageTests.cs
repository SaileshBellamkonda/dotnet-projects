// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Bunit.TestDoubles;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the pages of the shell and its router.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellPageTests : ShellTestContext
{
	[Fact]
	public void TheRootAddress_LeadsToTheStartPage()
	{
		Services.Configure<UiShellOptions>(options => options.StartPage = "/reports");

		Render<ShellStartPage>();

		Assert.Equal("http://localhost/reports", Services.GetRequiredService<NavigationManager>().Uri);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("/")]
	[InlineData(".")]
	public void WithoutAStartPageElsewhere_TheRootAddressNamesTheApplication(string? startPage)
	{
		Services.Configure<UiShellOptions>(options =>
		{
			options.ProductName = "Contoso Ops";
			options.StartPage = startPage;
		});

		IRenderedComponent<ShellStartPage> page = Render<ShellStartPage>();

		Assert.Equal("Contoso Ops", page.Find("h1").TextContent.Trim());
		Assert.Equal("http://localhost/", Services.GetRequiredService<NavigationManager>().Uri);
	}

	[Fact]
	public void TheErrorAndNotFoundPages_HaveOneHeading()
	{
		Assert.Single(Render<ShellNotFoundPage>().FindAll("h1"));
		Assert.Single(Render<ShellErrorPage>().FindAll("h1"));
	}

	[Fact]
	public void TheRouter_ShowsAPageOfAModuleInTheLayout()
	{
		IRenderedComponent<ShellRoutes> routes = RenderRoutes("sample-module-page");

		routes.WaitForAssertion(() => Assert.Equal("Sample module page", routes.Find("main h1").TextContent.Trim()));
	}

	[Fact]
	public void AnUnknownAddress_ShowsTheNotFoundPageInTheLayout()
	{
		IRenderedComponent<ShellRoutes> routes = RenderRoutes("nothing-here");

		routes.WaitForAssertion(() => Assert.Equal("Page not found", routes.Find("main h1").TextContent.Trim()));
	}

	[Fact]
	public void APageThatNeedsAUser_AsksAnAnonymousOneToSignIn()
	{
		IRenderedComponent<ShellRoutes> routes = RenderRoutes("sample-guarded-page");

		routes.WaitForAssertion(() => Assert.Equal("Sign in", routes.Find("main h1").TextContent.Trim()));
		Assert.DoesNotContain("Guarded content", routes.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void APageThatIsNotForTheSignedInUser_SaysWhoThatIs_AndOffersTheStartPageAndAnotherAccount()
	{
		RecordingSignInActions actions = new();
		Services.AddSingleton<IUiSignInActions>(actions);
		Authorization.SetAuthorized("alice", AuthorizationState.Unauthorized);

		IRenderedComponent<ShellRoutes> routes = RenderRoutes("sample-guarded-page");

		routes.WaitForAssertion(() => Assert.Equal("Access denied", Assert.Single(routes.FindAll("main h1")).TextContent.Trim()));
		Assert.Contains("You do not have permission to open this page.", routes.Find("main").TextContent, StringComparison.Ordinal);
		Assert.Contains("You are signed in as alice.", routes.Find("main").TextContent, StringComparison.Ordinal);
		Assert.Equal(".", routes.FindAll("main a").Single(static link => link.TextContent.Trim() == "Go to the start page").GetAttribute("href"));
		Assert.DoesNotContain("Guarded content", routes.Markup, StringComparison.Ordinal);

		routes.Find("main [data-testid=switch-account]").Click();

		Assert.True(actions.SignedOut);
	}

	[Fact]
	public void BeforeThePageIsInteractive_AnotherAccountIsALinkToTheSignOutPage()
	{
		Services.AddSingleton<IUiSignInActions>(new RecordingSignInActions());
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));

		IRenderedComponent<ShellAccessDenied> page = RenderDenied();

		Assert.Equal("authentication/logout", page.Find("a[data-testid=switch-account]").GetAttribute("href"));
	}

	[Fact]
	public void AHostThatCannotSignOut_OffersNoOtherAccount()
	{
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));

		IRenderedComponent<ShellAccessDenied> page = RenderDenied();

		Assert.Empty(page.FindAll("[data-testid=switch-account]"));
	}

	private IRenderedComponent<ShellAccessDenied> RenderDenied()
		=> Render<ShellAccessDenied>(parameters => parameters.Add(
			component => component.User,
			new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"))));

	private IRenderedComponent<ShellRoutes> RenderRoutes(string address)
	{
		// The registration comes first: setting the renderer up or resolving a service closes the collection.
		Services.AddUiModule(new UiModule("sample", typeof(ShellPageTests).Assembly));
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		return Render<ShellRoutes>();
	}

	private sealed class RecordingSignInActions : IUiSignInActions
	{
		public bool SignedOut { get; private set; }

		public Task SignInAsync(string? returnUrl, CancellationToken cancellationToken = default) => Task.CompletedTask;

		public Task SignOutAsync(CancellationToken cancellationToken = default)
		{
			SignedOut = true;
			return Task.CompletedTask;
		}
	}
}
