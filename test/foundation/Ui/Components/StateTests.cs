// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers the state views, the sign-in-again notices, the permission view and the error boundary.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StateTests : KitTestContext
{
	[Theory]
	[InlineData(null, "Loading…")]
	[InlineData("Loading the log…", "Loading the log…")]
	public void Loading_IsAStatusThatSaysWhatIsAwaitedOnce(string? message, string said)
	{
		IRenderedComponent<StateView> view = Render<StateView>(parameters => parameters
			.Add(component => component.Kind, ViewStateKind.Loading)
			.Add(component => component.Message, message));

		IElement state = view.Find("[data-testid=ui-state]");
		Assert.Equal("status", state.GetAttribute("role"));
		Assert.Equal(said, state.TextContent.Trim());
		Assert.Equal("true", view.Find("[data-testid=ui-state-spinner]").GetAttribute("aria-hidden"));
	}

	[Theory]
	[InlineData(ViewStateKind.Empty, "Nothing here yet", "There is nothing to show.", "status")]
	[InlineData(ViewStateKind.Error, "Something went wrong", "The content could not be loaded.", "alert")]
	[InlineData(ViewStateKind.SignInRequired, "Sign in again", "Your session has ended.", "status")]
	[InlineData(ViewStateKind.Forbidden, "Access denied", "You do not have permission to see this.", "status")]
	[InlineData(ViewStateKind.NotFound, "Not found", "There is nothing at this address.", "status")]
	[InlineData(ViewStateKind.FeatureOff, "Feature not available", "This server does not offer this feature.", "status")]
	public void EveryOtherKind_HasItsOwnHeadingAndExplanation(ViewStateKind kind, string title, string message, string role)
	{
		IRenderedComponent<StateView> view = Render<StateView>(parameters => parameters.Add(component => component.Kind, kind));

		IElement state = view.Find("[data-testid=ui-state]");
		Assert.Equal(title, view.Find("h2").TextContent.Trim());
		Assert.Contains(message, state.TextContent, StringComparison.Ordinal);
		Assert.Equal(role, state.GetAttribute("role"));
		Assert.Single(view.FindAll("[role]"));
		Assert.Single(view.FindAll("svg"));
		Assert.Empty(view.FindAll("h1, h3"));
		Assert.Empty(view.FindAll("button"));
	}

	[Theory]
	[InlineData(ViewStateKind.Error)]
	[InlineData(ViewStateKind.Empty)]
	public void WhatTheCallerGives_ReplacesTheDefaultsAndFollowsThem(ViewStateKind kind)
	{
		IRenderedComponent<StateView> view = Render<StateView>(parameters => parameters
			.Add(component => component.Kind, kind)
			.Add(component => component.Title, "No orders")
			.Add(component => component.Message, "Nothing was ordered today.")
			.Add(component => component.Class, "orders-state")
			.AddChildContent("<a href=\"orders/new\">New order</a>"));

		IElement state = view.Find("[data-testid=ui-state]");
		Assert.Contains("orders-state", state.ClassList);
		Assert.Equal("No orders", view.Find("h2").TextContent.Trim());
		Assert.Contains("Nothing was ordered today.", state.TextContent, StringComparison.Ordinal);
		Assert.Equal("orders/new", view.Find("a").GetAttribute("href"));
	}

	[Fact]
	public void Error_WithARetry_OffersIt()
	{
		int retries = 0;
		IRenderedComponent<StateView> view = Render<StateView>(parameters => parameters
			.Add(component => component.Kind, ViewStateKind.Error)
			.Add(component => component.OnRetry, () => retries++));

		view.Find("[data-testid=ui-state-retry]").Click();

		Assert.Equal(1, retries);
	}

	[Fact]
	public void SignInRequired_StartsASignInThatReturnsToThePage()
	{
		RecordingSignInActions actions = new();
		Services.AddSingleton<IUiSignInActions>(actions);
		Services.GetRequiredService<NavigationManager>().NavigateTo("instances?status=Failed");
		IRenderedComponent<SignInAgainNotice> notice = Render<SignInAgainNotice>();
		Assert.Equal("alert", Assert.Single(notice.FindAll("[role=alert]")).GetAttribute("role"));
		Assert.Contains("Your session has ended.", notice.Find("[data-testid=sign-in-notice]").TextContent, StringComparison.Ordinal);

		notice.Find("[data-testid=sign-in-again]").Click();

		Assert.Equal("/instances?status=Failed", actions.ReturnUrl);
	}

	[Fact]
	public void SignInRequiredNotice_ShowsTheBarOnceACallWasRefused()
	{
		UiSessionState session = new();
		Services.AddSingleton(session);
		IRenderedComponent<UiSignInRequiredNotice> notice = Render<UiSignInRequiredNotice>();
		Assert.DoesNotContain("Sign in again", notice.Markup, StringComparison.Ordinal);

		session.ReportSignInRequired();

		notice.WaitForAssertion(() => Assert.Contains("Sign in again", notice.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void SignInRequiredNotice_WithoutASession_ShowsNothing()
	{
		IRenderedComponent<UiSignInRequiredNotice> notice = Render<UiSignInRequiredNotice>();

		Assert.DoesNotContain("Sign in again", notice.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void SignInAgain_WithoutSignInActions_HasNoButton()
	{
		IRenderedComponent<SignInAgainNotice> notice = Render<SignInAgainNotice>();

		Assert.Empty(notice.FindAll("button"));
		Assert.Contains("Sign in again", notice.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("read", true)]
	[InlineData("write", false)]
	public void PermissionView_ShowsTheContentOnlyWithThePermission(string permission, bool shown)
	{
		using FakePermissions permissions = new("orders", "read");
		Services.AddSingleton<IUiPermissionProvider>(permissions);

		IRenderedComponent<PermissionView> view = RenderPermissionView("orders", permission);

		view.WaitForAssertion(() => Assert.Equal(shown, view.Markup.Contains("secret content", StringComparison.Ordinal)));
		Assert.Equal(!shown, view.Markup.Contains("Access denied", StringComparison.Ordinal));
	}

	[Fact]
	public void PermissionView_WithoutAProviderForTheModule_HidesTheContent()
	{
		using FakePermissions permissions = new("other", "read");
		Services.AddSingleton<IUiPermissionProvider>(permissions);

		IRenderedComponent<PermissionView> view = RenderPermissionView("orders", "read");

		Assert.DoesNotContain("secret content", view.Markup, StringComparison.Ordinal);
		Assert.Contains("Access denied", view.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void PermissionView_AfterAFailedLookup_OffersAnotherTry()
	{
		using FakePermissions permissions = new("orders", "read") { Fails = true };
		Services.AddSingleton<IUiPermissionProvider>(permissions);
		IRenderedComponent<PermissionView> view = RenderPermissionView("orders", "read");
		view.WaitForAssertion(() => Assert.Contains("Permissions could not be checked", view.Markup, StringComparison.Ordinal));

		permissions.Fails = false;
		view.Find("button").Click();

		view.WaitForAssertion(() => Assert.Contains("secret content", view.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void PermissionView_AsksAgainWhenThePermissionsChange()
	{
		using FakePermissions permissions = new("orders", "read");
		Services.AddSingleton<IUiPermissionProvider>(permissions);
		IRenderedComponent<PermissionView> view = RenderPermissionView("orders", "read");

		permissions.Revoke("read");

		view.WaitForAssertion(() => Assert.DoesNotContain("secret content", view.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void ErrorBoundary_ShowsAnErrorStateAndRendersAgainOnRetry()
	{
		bool fail = true;
		IRenderedComponent<UiErrorBoundary> boundary = Render<UiErrorBoundary>(parameters => parameters
			.AddChildContent<FailingContent>(content => content.Add(component => component.ShouldFail, () => fail)));
		Assert.Contains("This part of the page failed to load.", boundary.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("broken on purpose", boundary.Markup, StringComparison.Ordinal);

		fail = false;
		boundary.Find("[data-testid=ui-state-retry]").Click();

		boundary.WaitForAssertion(() => Assert.Contains("working content", boundary.Markup, StringComparison.Ordinal));
	}

	private IRenderedComponent<PermissionView> RenderPermissionView(string module, string permission)
		=> Render<PermissionView>(parameters => parameters
			.Add(component => component.ModuleId, module)
			.Add(component => component.Permission, permission)
			.AddChildContent("<p>secret content</p>"));

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the renderer.")]
	private sealed class FailingContent : ComponentBase
	{
		[Parameter]
		public Func<bool> ShouldFail { get; set; } = () => false;

		protected override void BuildRenderTree(RenderTreeBuilder builder)
		{
			if (ShouldFail())
			{
				throw new InvalidOperationException("broken on purpose");
			}

			builder.AddContent(0, "working content");
		}
	}

	private sealed class RecordingSignInActions : IUiSignInActions
	{
		public string? ReturnUrl { get; private set; }

		public Task SignInAsync(string? returnUrl, CancellationToken cancellationToken = default)
		{
			ReturnUrl = returnUrl;
			return Task.CompletedTask;
		}

		public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
	}

	private sealed class FakePermissions(string moduleId, params string[] granted) : IUiPermissionProvider, IDisposable
	{
		private readonly HashSet<string> _granted = new(granted, StringComparer.Ordinal);

		public event EventHandler? Changed;

		public string ModuleId => moduleId;

		public bool Fails { get; set; }

		public void Revoke(string permission)
		{
			_granted.Remove(permission);
			Changed?.Invoke(this, EventArgs.Empty);
		}

		public ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default)
			=> Fails
				? ValueTask.FromException<bool>(new InvalidOperationException("The lookup failed."))
				: ValueTask.FromResult(_granted.Contains(permission));

		public void Dispose() => Changed = null;
	}
}
