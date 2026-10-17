// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers the unauthorized view: its heading, message, links and the way to another account, before and after the page is
/// interactive.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiUnauthorizedViewTests : KitTestContext
{
	[Fact]
	public void TheView_HasTheTitleAsThePagesOnlyHeadingOne_AndTheMessageInAForbiddenState()
	{
		IRenderedComponent<UiUnauthorizedView> view = RenderView();

		Assert.Equal("No access here", Assert.Single(view.FindAll("h1")).TextContent.Trim());
		Assert.Contains("You may not open this.", view.Find("[data-testid=ui-state]").TextContent, StringComparison.Ordinal);
		Assert.Single(view.FindAll("[data-testid=ui-state]"));
	}

	[Fact]
	public void TheLinks_AreShownInTheState()
	{
		IRenderedComponent<UiUnauthorizedView> view = Render<UiUnauthorizedView>(parameters => parameters
			.Add(component => component.Title, "No access here")
			.Add(component => component.Message, "You may not open this.")
			.Add(component => component.ChildContent, (RenderFragment)(static builder =>
			{
				builder.OpenElement(0, "a");
				builder.AddAttribute(1, "href", "hubs/orders");
				builder.AddContent(2, "orders");
				builder.CloseElement();
			})));

		Assert.Equal("hubs/orders", view.Find("[data-testid=ui-state] a").GetAttribute("href"));
	}

	[Fact]
	public void TheUser_IsNamedWhenKnown_AndLeftOutWhenNot()
	{
		IRenderedComponent<UiUnauthorizedView> named = RenderView(User("alice"));
		IRenderedComponent<UiUnauthorizedView> unnamed = RenderView(new ClaimsPrincipal(new ClaimsIdentity("test")));
		IRenderedComponent<UiUnauthorizedView> none = RenderView();

		Assert.Contains("You are signed in as alice.", named.Markup, StringComparison.Ordinal);
		Assert.Contains("You are signed in.", unnamed.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("signed in", none.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AfterThePageIsInteractive_AnotherAccountIsAButtonThatSignsOut()
	{
		RecordingSignInActions actions = new();
		Services.AddSingleton<IUiSignInActions>(actions);
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));

		IRenderedComponent<UiUnauthorizedView> view = RenderView();
		view.Find("button[data-testid=switch-account]").Click();

		Assert.Equal("Sign in with another account", view.Find("[data-testid=switch-account]").TextContent.Trim());
		Assert.True(actions.SignedOut);
	}

	[Fact]
	public void BeforeThePageIsInteractive_AnotherAccountIsALinkToTheSignOutPage()
	{
		Services.AddSingleton<IUiSignInActions>(new RecordingSignInActions());
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));

		IRenderedComponent<UiUnauthorizedView> view = RenderView();

		Assert.Equal("authentication/logout", view.Find("a[data-testid=switch-account]").GetAttribute("href"));
		Assert.Empty(view.FindAll("button[data-testid=switch-account]"));
	}

	[Fact]
	public void AHostThatCannotSignOut_OffersNoOtherAccount()
	{
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));

		Assert.Empty(RenderView().FindAll("[data-testid=switch-account]"));
	}

	[Fact]
	public void TheView_RedirectsNowhere()
	{
		IRenderedComponent<UiUnauthorizedView> view = RenderView();

		Assert.Empty(view.FindAll("meta[http-equiv]"));
		Assert.Equal("http://localhost/", Services.GetRequiredService<NavigationManager>().Uri);
	}

	private static ClaimsPrincipal User(string name) => new(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "test"));

	private IRenderedComponent<UiUnauthorizedView> RenderView(ClaimsPrincipal? user = null)
		=> Render<UiUnauthorizedView>(parameters => parameters
			.Add(component => component.Title, "No access here")
			.Add(component => component.Message, "You may not open this.")
			.Add(component => component.User, user));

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
