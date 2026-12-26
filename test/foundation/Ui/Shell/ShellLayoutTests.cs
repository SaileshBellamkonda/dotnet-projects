// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the layout of the shell: its navigation, slots, skip link and user menu.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellLayoutTests : ShellTestContext
{
	[Fact]
	public void TheNavigation_LinksToThePagesOfTheModules()
	{
		Services.AddUiModule(new UiModule("sample", typeof(ShellLayoutTests).Assembly)
		{
			NavItems = [new("Entities", "entities")],
		});

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal("entities", layout.Find("aside nav[aria-label=Main] a").GetAttribute("href"));
	}

	[Fact]
	public void TheSlotsAndTheName_AreShownInTheirPlaces()
	{
		Services.Configure<UiShellOptions>(options =>
		{
			options.ProductName = "Contoso Ops";
			options.AppBarEnd = static builder => builder.AddMarkupContent(0, "<span id=\"bar-end\"></span>");
			options.NavHeader = static builder => builder.AddMarkupContent(0, "<span id=\"nav-header\"></span>");
			options.NavFooter = static builder => builder.AddMarkupContent(0, "<span id=\"nav-footer\"></span>");
			options.Footer = static builder => builder.AddMarkupContent(0, "<span id=\"page-footer\"></span>");
		});

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal("Contoso Ops", layout.Find("header .ui-shell-product").TextContent);
		Assert.NotNull(layout.Find("header #bar-end"));
		Assert.NotNull(layout.Find("aside #nav-header"));
		Assert.NotNull(layout.Find("aside #nav-footer"));
		Assert.NotNull(layout.Find("footer #page-footer"));
	}

	[Fact]
	public void TheSkipLink_LeadsToTheMainRegionOfTheCurrentPage()
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo("reports?page=2");

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal("./reports?page=2#ui-main", layout.Find("a.ui-shell-skip").GetAttribute("href"));
		Assert.Equal("-1", Assert.Single(layout.FindAll("main#ui-main")).GetAttribute("tabindex"));
		Assert.Empty(layout.FindAll("h1"));
		Assert.Empty(layout.FindAll("footer"));
	}

	[Fact]
	public void ASignedInUser_CanSignOut()
	{
		RecordingSignInActions actions = new();
		Services.AddSingleton<IUiSignInActions>(actions);
		Authorization.SetAuthorized("alice");
		IRenderedComponent<ShellLayout> layout = RenderLayout();

		layout.Find("button[aria-label='Account of alice']").Click();
		layout.WaitForElement("[data-testid=account-sign-out]").Click();

		Assert.True(actions.SignedOut);
	}

	[Fact]
	public void AnAnonymousUser_CanSignInAndComeBack()
	{
		RecordingSignInActions actions = new();
		Services.AddSingleton<IUiSignInActions>(actions);
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		Services.GetRequiredService<NavigationManager>().NavigateTo("reports");
		IRenderedComponent<ShellLayout> layout = RenderLayout();

		layout.FindAll("button").Single(button => button.TextContent.Trim() == "Sign in").Click();

		Assert.Equal("/reports", actions.ReturnUrl);
	}

	[Theory]
	[InlineData("reports?view=open", "%2Freports%3Fview%3Dopen")]
	[InlineData("not-found", "%2F")]
	[InlineData("error", "%2F")]
	public void AnAnonymousUser_OnAPageWithoutACircuit_SignsInThroughALink(string address, string escapedReturnAddress)
	{
		Services.AddSingleton<IUiSignInActions>(new RecordingSignInActions());
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal($"authentication/login?returnUrl={escapedReturnAddress}", layout.FindAll("header a").Single(link => link.TextContent.Trim() == "Sign in").GetAttribute("href"));
		Assert.DoesNotContain(layout.FindAll("header button"), static button => button.TextContent.Trim() == "Sign in");
	}

	// The account menu opens and closes by a click handler, which a page without a circuit does not have: there the name
	// is shown and the way out is a link to the page that asks to confirm, which holds the anti-forgery token.
	[Theory]
	[InlineData("not-found")]
	[InlineData("error")]
	public void ASignedInUser_OnAPageWithoutACircuit_SeesTheNameAndSignsOutThroughALink(string address)
	{
		Services.AddSingleton<IUiSignInActions>(new RecordingSignInActions());
		Authorization.SetAuthorized("alice");
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal("alice", layout.Find("header .ui-shell-user-name").TextContent.Trim());
		Assert.Equal("authentication/logout", layout.FindAll("header a").Single(link => link.TextContent.Trim() == "Sign out").GetAttribute("href"));
		Assert.Empty(layout.FindAll("header button[aria-label^='Account of']"));
	}

	[Fact]
	public void ASignedInUser_OnAPageWithoutACircuit_ThatCannotSignOut_SeesOnlyTheName()
	{
		Authorization.SetAuthorized("alice");
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal("alice", layout.Find("header .ui-shell-user-name").TextContent.Trim());
		Assert.DoesNotContain(layout.FindAll("header a"), static link => link.TextContent.Trim() == "Sign out");
		Assert.Empty(layout.FindAll("header button[aria-label^='Account of']"));
	}

	[Theory]
	[InlineData("reports", false)]
	[InlineData("not-found", true)]
	public void ASignedInUser_OnAPageThatIsInteractiveOrNotYet_KeepsTheAccountMenu(string address, bool isInteractive)
	{
		Services.AddSingleton<IUiSignInActions>(new RecordingSignInActions());
		Authorization.SetAuthorized("alice");
		SetRendererInfo(new RendererInfo(isInteractive ? "Server" : "Static", isInteractive));
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Single(layout.FindAll("header button[aria-label='Account of alice']"));
		Assert.Empty(layout.FindAll("header .ui-shell-user-name"));
		Assert.DoesNotContain(layout.FindAll("header a"), static link => link.TextContent.Trim() == "Sign out");
	}

	[Theory]
	[InlineData("not-found")]
	[InlineData("error")]
	public void APageWithoutACircuit_ThatReportsAFailure_LeavesOutWhatNeedsOne(string address)
	{
		AddModuleWithACommand();
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Empty(layout.FindAll("aside"));
		Assert.Empty(layout.FindAll("nav a"));
		Assert.Empty(layout.FindAll("button[aria-label$='navigation']"));
		Assert.Empty(layout.FindAll("button[aria-label='Appearance']"));
		Assert.Empty(layout.FindAll("button[aria-label='Search commands']"));
		Assert.Equal("Contoso", layout.Find("header .ui-shell-product").TextContent);
		Assert.Equal("content", layout.Find("main#ui-main").TextContent.Trim());
	}

	[Theory]
	[InlineData("reports", false)]
	[InlineData("not-found", true)]
	public void APageThatIsInteractiveOrNotYet_KeepsTheNavigation(string address, bool isInteractive)
	{
		AddModuleWithACommand();
		SetRendererInfo(new RendererInfo(isInteractive ? "Server" : "Static", isInteractive));
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Equal("entities", layout.Find("aside nav[aria-label=Main] a").GetAttribute("href"));
		Assert.Single(layout.FindAll("button[aria-label$='navigation']"));
		Assert.Single(layout.FindAll("button[aria-label='Appearance']"));
		Assert.Single(layout.FindAll("button[aria-label='Search commands']"));
	}

	[Fact]
	public void ARefusedApiCall_ShowsTheSignInAgainBarAboveThePage()
	{
		UiSessionState session = new();
		Services.AddSingleton(session);
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		Assert.DoesNotContain("Your session has ended", layout.Markup, StringComparison.Ordinal);

		session.ReportSignInRequired();

		layout.WaitForAssertion(() => Assert.Contains("Your session has ended", layout.Find("main#ui-main").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void TheLayout_HasTheProvidersOfTheOverlaysAndToasts()
	{
		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.NotNull(layout.FindComponent<OverlayProvider>());
		Assert.NotNull(layout.FindComponent<ToastProvider>());
	}

	[Fact]
	public void TheNavigationButton_ClosesAndOpensTheNavigation_AndSaysWhich()
	{
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		AssertNavigation(layout, open: true);

		layout.Find("[data-testid=nav-toggle]").Click();
		AssertNavigation(layout, open: false);

		layout.Find("[data-testid=nav-toggle]").Click();
		AssertNavigation(layout, open: true);
	}

	[Fact]
	public async Task OnANarrowScreen_TheNavigationStartsClosed_AndChoosingAPagePutsItAway()
	{
		IRenderedComponent<ShellLayout> layout = RenderLayout();

		await ResizeAsync(layout, 400).ConfigureAwait(true);
		await layout.WaitForAssertionAsync(() => AssertNavigation(layout, open: false)).ConfigureAwait(true);

		await layout.Find("[data-testid=nav-toggle]").ClickAsync(new()).ConfigureAwait(true);
		AssertNavigation(layout, open: true);

		await layout.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo("elsewhere")).ConfigureAwait(true);
		await layout.WaitForAssertionAsync(() => AssertNavigation(layout, open: false)).ConfigureAwait(true);
	}

	[Fact]
	public async Task OnAWideScreen_ChoosingAPageKeepsTheNavigation()
	{
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		await ResizeAsync(layout, 1200).ConfigureAwait(true);

		await layout.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo("elsewhere")).ConfigureAwait(true);

		AssertNavigation(layout, open: true);
	}

	// The script holds the keyboard only for a drawer that covers the page. What it does with it needs a browser.
	[Fact]
	public async Task TheScript_HoldsTheDrawer_OnlyWhileItCoversThePage()
	{
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		await ResizeAsync(layout, 1200).ConfigureAwait(true);
		Assert.Empty(Script.Invocations["holdDrawer"]);

		await ResizeAsync(layout, 400).ConfigureAwait(true);
		await layout.Find("[data-testid=nav-toggle]").ClickAsync(new()).ConfigureAwait(true);
		await layout.WaitForAssertionAsync(() => Assert.Single(Script.Invocations["holdDrawer"])).ConfigureAwait(true);

		// What the script calls for Escape.
		await layout.InvokeAsync(layout.Instance.CloseNavigationAsync).ConfigureAwait(true);
		await layout.WaitForAssertionAsync(() => AssertNavigation(layout, open: false)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the module is what the component under test has to do.")]
	public async Task AScriptThatArrivesAfterTheLayoutIsGone_IsReleasedAndAskedNothing()
	{
		ImportHandler import = new();
		JSInterop.AddInvocationHandler(import);
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		await ResizeAsync(layout, 400).ConfigureAwait(true);
		await layout.Find("[data-testid=nav-toggle]").ClickAsync(new()).ConfigureAwait(true);
		await DisposeComponentsAsync().ConfigureAwait(true);
		RecordingModule module = new();

		import.SetResult(module);

		await module.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.DoesNotContain("holdDrawer", module.Calls);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing them is what the component under test has to do.")]
	public async Task DisposingTheLayout_ReleasesTheHeldDrawerAndTheScript_Once()
	{
		RecordingModule hold = new();
		RecordingModule module = new() { Hold = hold };
		IRenderedComponent<ShellLayout> layout = await HoldTheDrawerAsync(module).ConfigureAwait(true);

		await layout.InvokeAsync(async () => await layout.Instance.DisposeAsync().ConfigureAwait(true)).ConfigureAwait(true);
		await layout.InvokeAsync(async () => await layout.Instance.DisposeAsync().ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(["dispose"], hold.Calls);
		Assert.True(hold.Released.IsCompletedSuccessfully);
		Assert.True(module.Released.IsCompletedSuccessfully);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing them is what the component under test has to do.")]
	public async Task DisposingTheLayout_AfterTheCircuitIsGone_DoesNotFail()
	{
		RecordingModule hold = new() { Failure = new JSDisconnectedException("gone") };
		IRenderedComponent<ShellLayout> layout = await HoldTheDrawerAsync(new() { Hold = hold }).ConfigureAwait(true);

		await layout.InvokeAsync(async () => await layout.Instance.DisposeAsync().ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Equal(["dispose"], hold.Calls);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "bUnit keeps the handler as long as the test context lives.")]
	public async Task AScriptThatFailsToLoad_LeavesTheDrawerToItsButton()
	{
		ImportHandler import = new();
		JSInterop.AddInvocationHandler(import);
		import.SetException(new JSException("no script"));
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		await ResizeAsync(layout, 400).ConfigureAwait(true);

		await layout.Find("[data-testid=nav-toggle]").ClickAsync(new()).ConfigureAwait(true);
		AssertNavigation(layout, open: true);
		await layout.Find("[data-testid=nav-toggle]").ClickAsync(new()).ConfigureAwait(true);

		AssertNavigation(layout, open: false);
	}

	// Opens the drawer of a narrow screen, so that the layout asks the module to hold it.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "bUnit keeps the handler as long as the test context lives.")]
	private async Task<IRenderedComponent<ShellLayout>> HoldTheDrawerAsync(RecordingModule module)
	{
		ImportHandler import = new();
		JSInterop.AddInvocationHandler(import);
		import.SetResult(module);
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));
		IRenderedComponent<ShellLayout> layout = RenderLayout();
		await ResizeAsync(layout, 400).ConfigureAwait(true);
		await layout.Find("[data-testid=nav-toggle]").ClickAsync(new()).ConfigureAwait(true);
		await layout.WaitForAssertionAsync(() => Assert.Contains("holdDrawer", module.Calls)).ConfigureAwait(true);

		return layout;
	}

	// The sidebar of Lumeo would take Ctrl+B, which a text field uses.
	[Fact]
	public void TheLayout_TakesNoShortcutForTheNavigation()
	{
		RenderLayout();

		Assert.Empty(JSInterop.Invocations["addShortcut"]);
	}

	private static void AssertNavigation(IRenderedComponent<ShellLayout> layout, bool open)
	{
		IElement button = layout.Find("[data-testid=nav-toggle]");

		Assert.Equal(open ? "true" : "false", button.GetAttribute("aria-expanded"));
		Assert.Equal(open ? "Close navigation" : "Open navigation", button.GetAttribute("aria-label"));
		Assert.Equal(open ? "expanded" : "collapsed", layout.Find("aside").GetAttribute("data-state"));
	}

	// What the script of Lumeo reports when the window changes its size.
	private Task ResizeAsync(IRenderedComponent<ShellLayout> layout, int width)
		=> layout.InvokeAsync(() => ((ResponsiveService)Services.GetRequiredService<IResponsiveService>()).OnViewportChange(width, 800));

	[Fact]
	public void TheHeaderItemsOfTheModules_AreShownInTheBar_BeforeThePalette_InOrderThenRegistration()
	{
		Services.AddUiModule(new UiModule("first", typeof(ShellLayoutTests).Assembly)
		{
			NavItems = [new("Entities", "entities")],
			HeaderItems = [new UiHeaderItem(typeof(ItemC), 2), new UiHeaderItem(typeof(ItemA), 1)],
		});
		Services.AddUiModule(new UiModule("second", typeof(ShellLayoutTests).Assembly)
		{
			HeaderItems = [new UiHeaderItem(typeof(ItemB), 1)],
		});
		SetRendererInfo(new RendererInfo("Server", isInteractive: true));

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		string[] ids = [.. layout.FindAll("header [data-header-item]").Select(static item => item.GetAttribute("data-header-item")!)];
		Assert.Equal(["a", "b", "c"], ids);
		string bar = layout.Find("header").InnerHtml;
		Assert.True(bar.Contains("data-testid=\"palette-trigger\"", StringComparison.Ordinal));
		Assert.True(bar.LastIndexOf("data-header-item", StringComparison.Ordinal) < bar.IndexOf("data-testid=\"palette-trigger\"", StringComparison.Ordinal));
	}

	[Fact]
	public void TheHeaderItems_AreLeftOut_OnAPageWithoutACircuit()
	{
		Services.AddUiModule(new UiModule("first", typeof(ShellLayoutTests).Assembly)
		{
			HeaderItems = [new UiHeaderItem(typeof(ItemA), 1)],
		});
		SetRendererInfo(new RendererInfo("Static", isInteractive: false));
		Services.GetRequiredService<NavigationManager>().NavigateTo("not-found");

		IRenderedComponent<ShellLayout> layout = RenderLayout();

		Assert.Empty(layout.FindAll("[data-header-item]"));
	}

	[Fact]
	public async Task AModuleWithNoHeaderItems_LeavesTheBarExactlyAsItWas()
	{
		string[] without = await BarShapeAsync(static _ => { }).ConfigureAwait(true);
		string[] with = await BarShapeAsync(static services => services.AddUiModule(new UiModule("sample", typeof(ShellLayoutTests).Assembly))).ConfigureAwait(true);

		Assert.Equal(without, with);
		Assert.DoesNotContain(with, static entry => entry.Contains("data-header-item", StringComparison.Ordinal));
	}

	private static async Task<string[]> BarShapeAsync(Action<IServiceCollection> register)
	{
		PlainShell host = new();
		await using (host.ConfigureAwait(false))
		{
			return Shape(host, register);
		}
	}

	private static string[] Shape(PlainShell host, Action<IServiceCollection> register)
	{
		register(host.Services);
		host.SetRendererInfo(new RendererInfo("Server", isInteractive: true));

		IRenderedComponent<ShellLayout> layout = host.Render<ShellLayout>(parameters => parameters
			.Add(component => component.Body, (RenderFragment)(builder => builder.AddContent(0, "content"))));

		return [.. layout.Find("header").QuerySelectorAll("*").Select(static element => $"{element.TagName}.{element.ClassName}")];
	}

	private sealed class PlainShell : ShellTestContext;

	// bUnit sets up a module only with its import already done, so the import gets a handler that waits for the test.
	private sealed class ImportHandler() : JSRuntimeInvocationHandler<IJSObjectReference>(
		static invocation => invocation.Identifier == "import" && Equals(invocation.Arguments[0], "./_content/GoldBull.Ui.Shell/shell.js"),
		isCatchAllHandler: false);

	// Stands for the module of the script: notes what it is asked, and says when it was released.
	private sealed class RecordingModule : IJSObjectReference
	{
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Released => _released.Task;

		public ConcurrentQueue<string> Calls { get; } = new();

		// What holdDrawer answers with, and what every call fails with.
		public IJSObjectReference? Hold { get; init; }

		public Exception? Failure { get; init; }

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			Calls.Enqueue(identifier);

			if (Failure is not null)
			{
				return ValueTask.FromException<TValue>(Failure);
			}

			return ValueTask.FromResult(identifier == "holdDrawer" ? (TValue)Hold! : default!);
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync()
		{
			_released.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Named by the tests.")]
	private sealed class ItemA : ComponentBase
	{
		protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "span");
			builder.AddAttribute(1, "data-header-item", "a");
			builder.CloseElement();
		}
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Named by the tests.")]
	private sealed class ItemB : ComponentBase
	{
		protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "span");
			builder.AddAttribute(1, "data-header-item", "b");
			builder.CloseElement();
		}
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Named by the tests.")]
	private sealed class ItemC : ComponentBase
	{
		protected override void BuildRenderTree(Microsoft.AspNetCore.Components.Rendering.RenderTreeBuilder builder)
		{
			builder.OpenElement(0, "span");
			builder.AddAttribute(1, "data-header-item", "c");
			builder.CloseElement();
		}
	}

	private void AddModuleWithACommand()
	{
		Services.Configure<UiShellOptions>(options => options.ProductName = "Contoso");
		Services.AddUiModule(new UiModule("sample", typeof(ShellLayoutTests).Assembly)
		{
			NavItems = [new("Entities", "entities")],
		});
	}

	private IRenderedComponent<ShellLayout> RenderLayout()
		=> Render<ShellLayout>(parameters => parameters
			.Add(component => component.Body, (RenderFragment)(builder => builder.AddContent(0, "content"))));

	private sealed class RecordingSignInActions : IUiSignInActions
	{
		public string? ReturnUrl { get; private set; }

		public bool SignedOut { get; private set; }

		public Task SignInAsync(string? returnUrl, CancellationToken cancellationToken = default)
		{
			ReturnUrl = returnUrl;
			return Task.CompletedTask;
		}

		public Task SignOutAsync(CancellationToken cancellationToken = default)
		{
			SignedOut = true;
			return Task.CompletedTask;
		}
	}
}
