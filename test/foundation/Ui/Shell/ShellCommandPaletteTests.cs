// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the command palette: opening it by keyboard and by its button, finding and running a command, closing it with
/// Escape, and what a user without a permission is not offered. The shortcut is the script of the shell's and the focus
/// is Lumeo's, so the tests stand in for the browser and check what is asked of it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellCommandPaletteTests : ShellTestContext
{
	private const string SCRIPT_PATH = "./_content/GoldBull.Ui.Shell/shell.js";

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	[Fact]
	public async Task ThePalette_OpensByKeyboard_FiltersAndRunsACommand()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();
		await palette.WaitForAssertionAsync(() => Assert.Single(Script.Invocations["watchPalette"])).ConfigureAwait(true);
		Assert.Empty(palette.FindAll("input"));

		// What the browser calls for Ctrl+K.
		await palette.InvokeAsync(() => palette.Instance.OpenPaletteAsync()).ConfigureAwait(true);

		await palette.WaitForAssertionAsync(() => Assert.Equal(["Reports", "Archive", "New report"], Titles(palette))).ConfigureAwait(true);
		// The trap of Lumeo keeps the focus inside the dialog.
		Assert.Single(JSInterop.Invocations["setupFocusTrap"]);

		await palette.Find("input[role=combobox]").InputAsync("CREATE insights").ConfigureAwait(true);
		Assert.Equal(["New report"], Titles(palette));

		await palette.Find("input[role=combobox]").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" }).ConfigureAwait(true);

		await palette.WaitForAssertionAsync(() => Assert.EndsWith("/reports/new?from=palette", Navigation.Uri, StringComparison.Ordinal)).ConfigureAwait(true);
		Assert.Empty(palette.FindAll("input"));
	}

	[Fact]
	public void Escape_ClosesThePaletteAndAsksForTheFocusToReturn()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();
		palette.Find("button[aria-label='Search commands']").Click();
		palette.WaitForElement("input[role=combobox]");

		palette.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "Escape" });

		palette.WaitForAssertion(() => Assert.Empty(palette.FindAll("input")));
		// Removing the trap is what gives the focus back.
		palette.WaitForAssertion(() => Assert.Single(JSInterop.Invocations["removeFocusTrap"]));
		Assert.Equal(Navigation.BaseUri, Navigation.Uri);
	}

	[Fact]
	public void TheArrowKeys_MoveTheChoiceAroundTheList()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();
		palette.WaitForAssertion(() => Assert.Equal("Reports", Chosen(palette)));

		Press(palette, "ArrowUp");
		Assert.Equal("New report", Chosen(palette));

		Press(palette, "ArrowDown");
		Press(palette, "ArrowDown");
		Assert.Equal("Archive", Chosen(palette));
		Assert.Equal(
			palette.Find("[role=option][aria-selected=true]").Id,
			palette.Find("input[role=combobox]").GetAttribute("aria-activedescendant"));
	}

	[Fact]
	public void EnterRightAfterOpening_RunsTheFirstCommand()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();
		palette.WaitForAssertion(() => Assert.Equal("Reports", Chosen(palette)));

		Press(palette, "Enter");

		palette.WaitForAssertion(() => Assert.EndsWith("/reports", Navigation.Uri, StringComparison.Ordinal));
	}

	[Fact]
	public void AMatchAfterATextThatFoundNothing_IsChosen()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();
		palette.Find("input[role=combobox]").Input("nothing like it");
		Assert.Empty(palette.FindAll("[role=option]"));

		palette.Find("input[role=combobox]").Input("archive");

		palette.WaitForAssertion(() => Assert.Equal("Archive", Chosen(palette)));
	}

	// The list of Lumeo keeps its own record of the entries, which has to follow what the text leaves of them.
	[Fact]
	public void AfterTheTextIsCleared_TheChoiceMovesInTheOrderOfTheList()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();
		palette.Find("input[role=combobox]").Input("create");
		Assert.Equal(["New report"], Titles(palette));
		Assert.Equal("New report", Chosen(palette));

		palette.Find("input[role=combobox]").Input(string.Empty);
		Assert.Equal(["Reports", "Archive", "New report"], Titles(palette));
		Assert.Equal("Reports", Chosen(palette));

		Press(palette, "ArrowDown");
		Assert.Equal("Archive", Chosen(palette));
	}

	[Fact]
	public void AKeyThatComposesACharacter_RunsNothing()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();
		Press(palette, "ArrowDown");

		palette.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "Enter", IsComposing = true });

		Assert.Equal(Navigation.BaseUri, Navigation.Uri);
	}

	[Fact]
	public void TheDialog_IsNamed()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();

		string? labelledBy = palette.Find("[role=dialog]").GetAttribute("aria-labelledby");

		Assert.Equal("Command palette", palette.Find($"#{labelledBy}").TextContent.Trim());
	}

	[Fact]
	public void TheCloseButton_ClosesThePalette()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();

		palette.Find("[data-testid=palette-close]").Click();

		Assert.Empty(palette.FindAll("input"));
	}

	[Fact]
	public void ATextThatFindsNothing_SaysSoAndEnterDoesNothing()
	{
		AddReports();
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();
		palette.Find("button[aria-label='Search commands']").Click();
		palette.WaitForElement("[role=option]");

		palette.Find("input[role=combobox]").Input("nothing like it");
		palette.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "Enter" });

		Assert.Equal("No command matches.", palette.Find("[role=status]").TextContent);
		Assert.NotEmpty(palette.FindAll("input"));
		Assert.Equal(Navigation.BaseUri, Navigation.Uri);
	}

	[Fact]
	public void CommandsTheUserLacksAPermissionFor_AreAbsent()
	{
		Services.AddSingleton<IUiPermissionProvider>(new FakePermissions("guarded", "reports.read", "reports.feature"));
		Services.AddUiModule(new UiModule("guarded", typeof(ShellCommandPaletteTests).Assembly)
		{
			NavItems =
			[
				new("Granted", "granted") { RequiredPermission = "reports.read" },
				new("Refused", "refused") { RequiredPermission = "reports.write" },
			],
			Commands =
			[
				new UiCommand("Both granted", "both") { RequiredPermissions = ["reports.read", "reports.feature"] },
				new UiCommand("One refused", "one") { RequiredPermissions = ["reports.read", "reports.write"] },
				new UiCommand("Open to all", "open"),
			],
		});
		Services.AddUiModule(new UiModule("unprovided", typeof(ShellCommandPaletteTests).Assembly)
		{
			Commands = [new UiCommand("Unanswered", "unanswered") { RequiredPermissions = ["reports.read"] }],
		});
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();

		palette.Find("button[aria-label='Search commands']").Click();

		palette.WaitForAssertion(() => Assert.Equal(["Granted", "Both granted", "Open to all"], Titles(palette)));
	}

	[Fact]
	public void AFailedLookup_HidesTheCommandUntilTheNextOpening()
	{
		FakePermissions permissions = new("guarded", "reports.read") { Fails = true };
		Services.AddSingleton<IUiPermissionProvider>(permissions);
		Services.AddUiModule(new UiModule("guarded", typeof(ShellCommandPaletteTests).Assembly)
		{
			Commands = [new UiCommand("New report", "reports/new") { RequiredPermissions = ["reports.read"] }],
		});
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();
		palette.Find("button[aria-label='Search commands']").Click();
		palette.WaitForAssertion(() => Assert.Equal("No command matches.", palette.Find("[role=status]").TextContent));

		palette.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = "Escape" });
		permissions.Fails = false;
		palette.Find("button[aria-label='Search commands']").Click();

		palette.WaitForAssertion(() => Assert.Equal(["New report"], Titles(palette)));
	}

	[Fact]
	public void WithoutAnythingToOffer_ThereIsNoPalette()
	{
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();

		Assert.Empty(palette.FindAll("button"));
		Assert.Empty(palette.FindAll("[role=dialog]"));
		Assert.Empty(Script.Invocations["watchPalette"]);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the module is what the component under test has to do.")]
	public async Task AScriptThatArrivesAfterThePaletteIsGone_IsReleased()
	{
		AddReports();
		JSRuntimeInvocationHandler<IJSObjectReference> import = SetupImport(SCRIPT_PATH);
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();
		await palette.WaitForAssertionAsync(() => Assert.Single(JSInterop.Invocations["import"])).ConfigureAwait(true);
		await DisposeComponentsAsync().ConfigureAwait(true);
		RecordingModule module = new();

		import.SetResult(module);

		await module.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the handle is what the component under test has to do.")]
	public async Task AShortcutWatcherThatArrivesAfterThePaletteIsGone_IsReleased()
	{
		AddReports();
		ImportHandler import = new(SCRIPT_PATH);
		JSInterop.AddInvocationHandler(import);
		LateModule module = new();
		import.SetResult(module);
		Render<ShellCommandPalette>();
		await module.Asked.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await DisposeComponentsAsync().ConfigureAwait(true);

		module.Answer();

		await module.Handle.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["dispose"], module.Handle.Calls);
	}

	[Fact]
	public void TheTopBar_HoldsTheButtonOfThePalette()
	{
		AddReports();

		IRenderedComponent<ShellLayout> layout = Render<ShellLayout>(parameters => parameters
			.Add(component => component.Body, (RenderFragment)(builder => builder.AddContent(0, "content"))));

		Assert.NotNull(layout.Find("header button[aria-label='Search commands']"));
	}

	[Fact]
	public void ACommandOfAModuleWithAResolver_GoesToTheAddressTheResolverGivesWhenItIsChosen()
	{
		AddReports();
		Services.AddUiModule(new UiModule("hubbed", typeof(ShellCommandPaletteTests).Assembly)
		{
			NavItems = [new("Instances", "hubs/a/instances")],
			Commands = [new UiCommand("Start", "hubs/a/start?x=1")],
		});
		HubResolver resolver = new("hubbed");
		Services.AddScoped<IUiNavLinkResolver>(_ => resolver);
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();

		// The choice is made after the palette was shown: the address is the one of that moment.
		resolver.To = "hubs/b";
		palette.FindAll("[role=option]").Single(static option => option.TextContent.Contains("Start", StringComparison.Ordinal)).Click();

		palette.WaitForAssertion(() => Assert.EndsWith("/hubs/b/start?x=1", Navigation.Uri, StringComparison.Ordinal));
	}

	[Fact]
	public void ACommandOfAModuleWithoutAResolver_GoesWhereItAlwaysDid()
	{
		AddReports();
		Services.AddScoped<IUiNavLinkResolver>(static _ => new HubResolver("other"));
		IRenderedComponent<ShellCommandPalette> palette = OpenPalette();

		palette.FindAll("[role=option]").Single(static option => option.TextContent.Contains("New report", StringComparison.Ordinal)).Click();

		palette.WaitForAssertion(() => Assert.EndsWith("/reports/new?from=palette", Navigation.Uri, StringComparison.Ordinal));
	}

	private sealed class HubResolver(string moduleId) : IUiNavLinkResolver
	{
		public string ModuleId => moduleId;

		public string To { get; set; } = "hubs/a";

		public event EventHandler? Changed
		{
			add { }
			remove { }
		}

		public string Resolve(string href) => href.StartsWith("hubs/a", StringComparison.Ordinal) ? To + href["hubs/a".Length..] : href;
	}

	private static void Press(IRenderedComponent<ShellCommandPalette> palette, string key)
		=> palette.Find("input[role=combobox]").KeyDown(new KeyboardEventArgs { Key = key });

	private IRenderedComponent<ShellCommandPalette> OpenPalette()
	{
		IRenderedComponent<ShellCommandPalette> palette = Render<ShellCommandPalette>();
		palette.Find("button[aria-label='Search commands']").Click();
		palette.WaitForElement("[role=option]");

		return palette;
	}

	private static IEnumerable<string> Titles(IRenderedComponent<ShellCommandPalette> palette)
		=> [.. palette.FindAll(".ui-shell-palette-title").Select(static title => title.TextContent)];

	private static string Chosen(IRenderedComponent<ShellCommandPalette> palette)
		=> palette.Find("[role=option][aria-selected=true] .ui-shell-palette-title").TextContent;

	private void AddReports() => Services.AddUiModule(new UiModule("reports", typeof(ShellCommandPaletteTests).Assembly)
	{
		NavItems =
		[
			new("Reports", "reports"),
			new("Archive", "reports/archive") { Order = 1 },
		],
		Commands = [new UiCommand("New report", "reports/new?from=palette") { Category = "Insights", Keywords = ["create"] }],
	});

	private ImportHandler SetupImport(string path)
	{
		ImportHandler import = new(path);
		JSInterop.AddInvocationHandler(import);

		return import;
	}

	// bUnit sets up a module only with its import already done, so the import gets a handler that waits for the test.
	private sealed class ImportHandler(string path) : JSRuntimeInvocationHandler<IJSObjectReference>(
		invocation => invocation.Identifier == "import" && Equals(invocation.Arguments[0], path),
		isCatchAllHandler: false);

	// Stands for a module of the script, and says when it was released.
	private sealed class RecordingModule : IJSObjectReference
	{
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Released => _released.Task;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
			=> ValueTask.FromResult<TValue>(default!);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync()
		{
			_released.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}

	// A module whose "watchPalette" answers when the test says so, with a handle that records what is done with it.
	private sealed class LateModule : IJSObjectReference
	{
		private readonly TaskCompletionSource<IJSObjectReference> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Asked => _asked.Task;

		public Handle Handle { get; } = new();

		public void Answer() => _answer.SetResult(Handle);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			if (identifier != "watchPalette")
			{
				return ValueTask.FromResult<TValue>(default!);
			}

			_asked.TrySetResult();

			return new ValueTask<TValue>(AnswerAsync<TValue>());
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private async Task<TValue> AnswerAsync<TValue>() => (TValue)await _answer.Task.ConfigureAwait(false);
	}

	private sealed class Handle : IJSObjectReference
	{
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public List<string> Calls { get; } = [];

		public Task Released => _released.Task;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			Calls.Add(identifier);

			return ValueTask.FromResult<TValue>(default!);
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync()
		{
			_released.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class FakePermissions(string moduleId, params string[] granted) : IUiPermissionProvider
	{
		private readonly HashSet<string> _granted = new(granted, StringComparer.Ordinal);

		// Nothing the palette does depends on the event: it asks at every opening.
		public event EventHandler? Changed
		{
			add { }
			remove { }
		}

		public string ModuleId => moduleId;

		public bool Fails { get; set; }

		public ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default)
			=> Fails
				? ValueTask.FromException<bool>(new InvalidOperationException("The lookup failed."))
				: ValueTask.FromResult(_granted.Contains(permission));
	}
}
