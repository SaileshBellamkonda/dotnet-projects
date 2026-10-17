// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace GoldBull.Ui.Shell;

/// <summary>
/// Covers the appearance panel and the scope that applies and stores what is chosen in it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ShellAppearanceMenuTests : ShellTestContext
{
	private readonly RecordingStore _store = new();

	/// <summary>Takes the place of the store of the browser, as a host can.</summary>
	public ShellAppearanceMenuTests() => Services.AddSingleton<IUiPreferenceStore>(_store);

	[Fact]
	public void ThePanel_OffersExactlyWhatTheHostAllows_WithTheCurrentChoiceShown()
	{
		Services.Configure<UiShellOptions>(static options =>
		{
			options.Appearance.Schemes = ["goldbull", "blue"];
			options.Appearance.Radii = [0.5m, 1m];
		});

		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		IElement trigger = scope.Find("[data-testid=appearance-trigger]");
		Assert.Equal("Appearance", trigger.GetAttribute("aria-label"));
		Open(scope);

		Assert.Equal("Appearance", scope.Find("[role=dialog]").GetAttribute("aria-label"));
		Assert.Equal(["Mode", "Colour scheme", "Style", "Base colour", "Radius"], Labels(scope));
		Assert.Equal(["System", "GoldBull", "Default", "Slate", "0.5 rem"], Shown(scope));
		Assert.Equal(["GoldBull", "Blue"], Items(scope, "scheme", "Colour scheme"));
		Assert.Equal(["0.5 rem", "1 rem"], Items(scope, "radius", "Radius"));
		Assert.Equal(["System", "Light", "Dark"], Items(scope, "mode", "Mode"));
	}

	[Fact]
	public void EveryDropDown_IsNamedByItsLabel()
	{
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		Open(scope);

		Assert.Equal(
			scope.FindAll("[role=combobox]").Select(static box => box.Id),
			scope.FindAll("label").Select(static label => label.GetAttribute("for")));
	}

	[Fact]
	public void AChoiceWithOneEntry_IsLeftOut()
	{
		Services.Configure<UiShellOptions>(static options =>
		{
			options.Appearance.Styles = ["default"];
			options.Appearance.BaseColors = ["slate"];
		});

		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		Open(scope);

		Assert.Equal(["Mode", "Colour scheme", "Radius"], Labels(scope));
		Assert.Equal(3, scope.FindAll("[role=combobox]").Count);
	}

	[Fact]
	public void WithNothingToChoose_ThereIsNoButton()
	{
		Services.Configure<UiShellOptions>(static options =>
		{
			options.Appearance.Modes = [ShellColorMode.System];
			options.Appearance.Schemes = ["goldbull"];
			options.Appearance.Styles = ["default"];
			options.Appearance.BaseColors = ["slate"];
			options.Appearance.Radii = [0.5m];
		});

		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();

		Assert.Empty(scope.FindAll("button"));
	}

	[Theory]
	[InlineData("mode", "Dark", "Dark", "themeManager.setMode", "dark")]
	[InlineData("scheme", "blue", "Blue", "themeManager.setScheme", "blue")]
	[InlineData("style", "new-york", "New York", "setStyle", "new-york")]
	[InlineData("base", "stone", "Stone", "setBaseColor", "stone")]
	[InlineData("radius", "0.75", "0.75 rem", "setRadius", "0.75")]
	public async Task AChoice_IsAppliedAtOnceAndStored(string choice, string value, string text, string call, string argument)
	{
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		Open(scope);

		OpenDropDown(scope, choice);

		await scope.Find($"[data-testid='appearance-{choice}-{value}']").ClickAsync(new()).ConfigureAwait(true);

		await scope.WaitForAssertionAsync(() => Assert.Single(_store.Written)).ConfigureAwait(true);
		Assert.Equal(argument, Assert.Single(JSInterop.Invocations[call]).Arguments[0]);
		// The panel stays open, and shows what was chosen.
		await scope.WaitForAssertionAsync(() => Assert.Equal(text, scope.Find($"[data-testid=appearance-{choice}]").TextContent.Trim())).ConfigureAwait(true);
	}

	[Fact]
	public void TheStoredAppearance_IsAppliedOnceThePageIsInteractive()
	{
		_store.Held = new(ShellColorMode.Dark, "blue", "default", "slate", 0.5m);

		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();

		scope.WaitForAssertion(() => Assert.Equal("blue", Assert.Single(JSInterop.Invocations["themeManager.setScheme"]).Arguments[0]));
		Assert.Single(JSInterop.Invocations["themeManager.setMode"]);
		Assert.Empty(Script.Invocations["setStyle"]);
		Assert.Empty(_store.Written);
		Open(scope);
		Assert.Equal("Dark", scope.Find("[data-testid=appearance-mode]").TextContent.Trim());
	}

	[Fact]
	public void AStoredValueTheHostDoesNotOffer_IsNotApplied()
	{
		_store.Held = new(ShellColorMode.System, "\"><script>", "default", "slate", 0.5m);

		RenderScope();

		Assert.Empty(JSInterop.Invocations["themeManager.setScheme"]);
	}

	// What came with the request and is in no store, such as the mode of the cookie of an earlier version.
	[Fact]
	public void AnAppearanceOfTheRequestThatNoStoreHolds_IsStored()
	{
		IRenderedComponent<ShellAppearanceScope> scope = Render<ShellAppearanceScope>(parameters => parameters
			.Add(component => component.Initial, """{"mode":"dark","scheme":"goldbull","style":"default","baseColor":"slate","radius":0.5}""")
			.AddChildContent<ShellAppearanceMenu>());

		scope.WaitForAssertion(() => Assert.Equal(ShellColorMode.Dark, Assert.Single(_store.Written).Mode));
	}

	[Fact]
	public void ADefaultAppearance_IsNotStoredByItself()
	{
		RenderScope();

		Assert.Empty(_store.Written);
	}

	[Fact]
	public async Task AChangeMadeElsewhere_IsStored()
	{
		Script.Setup<string?>("readAppearance").SetResult("""{"mode":"light","scheme":"rose","style":"default","baseColor":"slate","radius":0.5}""");
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();

		await scope.InvokeAsync(() => scope.Instance.ReportAppearanceChangeAsync()).ConfigureAwait(true);

		Assert.Equal("rose", Assert.Single(_store.Written).Scheme);
	}

	[Fact]
	public async Task AChangeElsewhereToSomethingTheHostDoesNotOffer_IsPutBack()
	{
		Services.Configure<UiShellOptions>(static options => options.Appearance.Schemes = ["goldbull", "blue"]);
		Script.Setup<string?>("readAppearance").SetResult("""{"mode":"system","scheme":"rose","style":"default","baseColor":"slate","radius":0.5}""");
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();

		await scope.InvokeAsync(() => scope.Instance.ReportAppearanceChangeAsync()).ConfigureAwait(true);

		Assert.Equal("goldbull", Assert.Single(JSInterop.Invocations["themeManager.setScheme"]).Arguments[0]);
		Assert.Empty(_store.Written);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The component under test releases the module.")]
	public async Task AChoiceMadeBeforeTheScriptHasArrived_ReachesThePageOnceItHas()
	{
		const string script = "./_content/GoldBull.Ui.Shell/shell.js";
		ImportHandler import = new(script);
		JSInterop.AddInvocationHandler(import);
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		ShellAppearance chosen = new(ShellColorMode.Dark, "blue", "new-york", "slate", 0.5m);

		await scope.InvokeAsync(() => scope.Instance.ChooseAsync(chosen)).ConfigureAwait(true);
		CallRecordingModule module = new();
		import.SetResult(module);

		await scope.WaitForAssertionAsync(() => Assert.Equal(["setStyle"], module.Calls.Where(static call => call.StartsWith("set", StringComparison.Ordinal)))).ConfigureAwait(true);
		Assert.Equal("blue", Assert.Single(JSInterop.Invocations["themeManager.setScheme"]).Arguments[0]);
		Assert.Single(JSInterop.Invocations["themeManager.setMode"]);
	}

	[Fact]
	public async Task AChoiceMadeWhileTheStoreIsRead_IsNotReplacedByWhatItHeld()
	{
		TaskCompletionSource<ShellAppearance?> read = new();
		_store.Reading = read.Task;
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		ShellAppearance chosen = new(ShellColorMode.System, "blue", "default", "slate", 0.5m);

		await scope.InvokeAsync(() => scope.Instance.ChooseAsync(chosen)).ConfigureAwait(true);
		await scope.InvokeAsync(() => read.SetResult(chosen with { Scheme = "rose" })).ConfigureAwait(true);

		await scope.WaitForAssertionAsync(() => Assert.Single(Script.Invocations["watchAppearance"])).ConfigureAwait(true);
		Assert.Equal(chosen, scope.Instance.Current);
		Assert.Equal("blue", Assert.Single(JSInterop.Invocations["themeManager.setScheme"]).Arguments[0]);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The services of the context own the factory.")]
	public async Task AStoreThatCannotBeRead_LeavesTheRenderedAppearanceAndTheScopeAtWork()
	{
		_store.Failure = new InvalidOperationException("The database is away.");
		RecordingLoggers loggers = new();
		Services.AddSingleton<ILoggerFactory>(loggers);

		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();

		await scope.WaitForAssertionAsync(() => Assert.Single(Script.Invocations["watchAppearance"])).ConfigureAwait(true);
		Assert.Empty(JSInterop.Invocations["themeManager.setScheme"]);
		Assert.Same(_store.Failure, Assert.Single(loggers.Exceptions));
		Assert.False(Renderer.UnhandledException.IsCompleted);
	}

	[Fact]
	public async Task AStoreThatCannotBeWritten_StillAppliesTheChoice()
	{
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		_store.Failure = new TimeoutException("The database is away.");
		ShellAppearance chosen = new(ShellColorMode.System, "blue", "default", "slate", 0.5m);

		await scope.InvokeAsync(() => scope.Instance.ChooseAsync(chosen)).ConfigureAwait(true);

		Assert.Equal(chosen, scope.Instance.Current);
		Assert.Equal("blue", Assert.Single(JSInterop.Invocations["themeManager.setScheme"]).Arguments[0]);

		Script.Setup<string?>("readAppearance").SetResult("""{"mode":"system","scheme":"rose","style":"default","baseColor":"slate","radius":0.5}""");
		await scope.InvokeAsync(() => scope.Instance.ReportAppearanceChangeAsync()).ConfigureAwait(true);

		Assert.Equal("rose", scope.Instance.Current.Scheme);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the module is what the component under test has to do.")]
	public async Task AScriptThatArrivesAfterTheScopeIsGone_IsReleased()
	{
		const string script = "./_content/GoldBull.Ui.Shell/shell.js";
		ImportHandler import = new(script);
		JSInterop.AddInvocationHandler(import);
		IRenderedComponent<ShellAppearanceScope> scope = RenderScope();
		await scope.WaitForAssertionAsync(() => Assert.Single(JSInterop.Invocations["import"], static invocation => Equals(invocation.Arguments[0], script))).ConfigureAwait(true);
		await DisposeComponentsAsync().ConfigureAwait(true);
		RecordingModule module = new();

		import.SetResult(module);

		await module.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the handle is what the component under test has to do.")]
	public async Task AnAppearanceWatcherThatArrivesAfterTheScopeIsGone_IsReleased()
	{
		ImportHandler import = new("./_content/GoldBull.Ui.Shell/shell.js");
		JSInterop.AddInvocationHandler(import);
		LateModule module = new();
		import.SetResult(module);
		RenderScope();
		await module.Asked.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await DisposeComponentsAsync().ConfigureAwait(true);

		module.Answer();

		await module.Handle.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["dispose"], module.Handle.Calls);
	}

	private static void Open(IRenderedComponent<ShellAppearanceScope> scope)
	{
		scope.Find("[data-testid=appearance-trigger]").Click();
		scope.WaitForElement("[role=combobox]");
	}

	private static void OpenDropDown(IRenderedComponent<ShellAppearanceScope> scope, string choice)
	{
		scope.Find($"[data-testid=appearance-{choice}]").Click();
		scope.WaitForElement($"[data-testid^=appearance-{choice}-]");
	}

	private static IEnumerable<string> Labels(IRenderedComponent<ShellAppearanceScope> scope)
		=> scope.FindAll("label").Select(static label => label.TextContent.Trim());

	private static IEnumerable<string> Shown(IRenderedComponent<ShellAppearanceScope> scope)
		=> scope.FindAll("[role=combobox]").Select(static box => box.TextContent.Trim());

	// The entries of a drop-down, whose list carries the name of the choice. The current entry is the one it has selected.
	private static List<string> Items(IRenderedComponent<ShellAppearanceScope> scope, string choice, string title)
	{
		OpenDropDown(scope, choice);
		string chosen = scope.Find($"[data-testid=appearance-{choice}]").TextContent.Trim();
		Assert.Equal(chosen, scope.Find($"[role=listbox][aria-label='{title}'] [role=option][aria-selected=true]").TextContent.Trim());
		List<string> items = [.. scope.FindAll($"[role=listbox][aria-label='{title}'] [role=option]").Select(static item => item.TextContent.Trim())];
		scope.Find($"[data-testid=appearance-{choice}]").Click();
		scope.WaitForAssertion(() => Assert.Empty(scope.FindAll("[role=option]")));

		return items;
	}

	private IRenderedComponent<ShellAppearanceScope> RenderScope()
		=> Render<ShellAppearanceScope>(parameters => parameters.AddChildContent<ShellAppearanceMenu>());

	private sealed class RecordingStore : IUiPreferenceStore
	{
		public event EventHandler<UiPreferenceChangedEventArgs>? Changed
		{
			add { }
			remove { }
		}

		public ShellAppearance? Held { get; set; }

		public List<ShellAppearance> Written { get; } = [];

		public Task<ShellAppearance?>? Reading { get; set; }

		public Exception? Failure { get; set; }

		public ValueTask<T?> GetAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default)
		{
			if (Failure is not null)
			{
				return ValueTask.FromException<T?>(Failure);
			}

			// The held task itself, so that what waits for it runs as soon as the test completes it.
			return Reading is null ? ValueTask.FromResult((T?)(object?)Held) : new ValueTask<T?>((Task<T?>)(object)Reading);
		}

		public ValueTask SetAsync<T>(UiPreferenceKey<T> key, T value, CancellationToken cancellationToken = default)
		{
			if (Failure is not null)
			{
				return ValueTask.FromException(Failure);
			}

			Written.Add((ShellAppearance)(object)value!);

			return ValueTask.CompletedTask;
		}

		public ValueTask RemoveAsync<T>(UiPreferenceKey<T> key, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	private sealed class CallRecordingModule : IJSObjectReference
	{
		public List<string> Calls { get; } = [];

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			Calls.Add(identifier);

			return ValueTask.FromResult<TValue>(default!);
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	// Keeps what is logged with an exception.
	private sealed class RecordingLoggers : ILoggerFactory, ILogger
	{
		public List<Exception> Exceptions { get; } = [];

		public ILogger CreateLogger(string categoryName) => this;

		public void AddProvider(ILoggerProvider provider)
		{
		}

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (exception is not null)
			{
				Exceptions.Add(exception);
			}
		}

		public void Dispose()
		{
		}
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

	// A module whose "watchAppearance" answers when the test says so, with a handle that records what is done with it.
	private sealed class LateModule : IJSObjectReference
	{
		private readonly TaskCompletionSource<IJSObjectReference> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Asked => _asked.Task;

		public Handle Handle { get; } = new();

		public void Answer() => _answer.SetResult(Handle);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			if (identifier != "watchAppearance")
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
}
