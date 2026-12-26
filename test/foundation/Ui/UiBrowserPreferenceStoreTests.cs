// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Browser;

using Microsoft.JSInterop;

namespace GoldBull.Ui;

/// <summary>
/// Covers the default preference store: what it keeps in the browser, and what it does while there is no browser to ask.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test owns what it creates; the stores hold nothing outside the process.")]
public sealed partial class UiBrowserPreferenceStoreTests : BunitContext
{
	private const string STORAGE_KEY = "ui.pref.workflow.filter";

	private static readonly UiPreferenceKey<Filter> _filter = new("workflow", "filter", PreferenceContext.Default.Filter);
	private static readonly UiPreferenceKey<Filter> _visible = new("workflow", "filter", PreferenceContext.Default.Filter, serverVisible: true);

	private readonly BunitJSModuleInterop _script;
	private readonly SwitchableRuntime _runtime;

	/// <summary>Sets up the script of the kit, which answers nothing until a test says so.</summary>
	public UiBrowserPreferenceStoreTests()
	{
		_script = JSInterop.SetupModule("./_content/GoldBull.Ui/ui.js");
		_script.Mode = JSRuntimeMode.Loose;
		_runtime = new SwitchableRuntime(JSInterop.JSRuntime);
	}

	[Fact]
	public void Constructing_AsksTheBrowserNothing()
	{
		_ = new UiBrowserPreferenceStore(_runtime);

		Assert.Equal(0, _runtime.Calls);
		Assert.Empty(JSInterop.Invocations);
	}

	[Fact]
	public async Task AValueThatWasSet_IsStoredAsJsonAndReadBack()
	{
		UiBrowserPreferenceStore store = new(_runtime);

		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([STORAGE_KEY, """{"Status":"Failed","Take":20}"""], Assert.Single(_script.Invocations["writeStorage"]).Arguments);
		Assert.Equal(new Filter("Failed", 20), await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AValueOfAnEarlierVisit_IsReadFromStorage()
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Running","Take":5}""");
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.Equal(new Filter("Running", 5), await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task ARemovedValue_IsGoneFromStorageAndFromTheStore()
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Running","Take":5}""");
		UiBrowserPreferenceStore store = new(_runtime);

		await store.RemoveAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([STORAGE_KEY], Assert.Single(_script.Invocations["removeStorage"]).Arguments);
		Assert.Null(await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task SettingAndRemoving_RaiseChanged()
	{
		UiBrowserPreferenceStore store = new(_runtime);
		List<(string, string, bool, bool)> changes = Record(store);

		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await store.RemoveAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([("workflow", "filter", false, false), ("workflow", "filter", true, false)], changes);
	}

	[Theory]
	[InlineData("not json")]
	[InlineData("[1]")]
	public async Task StoredDataThatCannotBeRead_CountsAsAbsent(string stored)
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult(stored);
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.Null(await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task WhileThePageIsRenderedAhead_AWriteIsHeldAndNotPersisted()
	{
		_runtime.Interactive = false;
		UiBrowserPreferenceStore store = new(_runtime);
		List<(string, string, bool, bool)> changes = Record(store);

		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(new Filter("Failed", 20), await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Single(changes);
		Assert.Empty(JSInterop.Invocations);

		await store.RemoveAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(JSInterop.Invocations);
	}

	[Fact]
	public async Task OnceThePageIsInteractive_AWriteIsPersisted()
	{
		_runtime.Interactive = false;
		UiBrowserPreferenceStore store = new(_runtime);
		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		_runtime.Interactive = true;
		await store.SetAsync(_filter, new Filter("Running", 5), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([STORAGE_KEY, """{"Status":"Running","Take":5}"""], Assert.Single(_script.Invocations["writeStorage"]).Arguments);
	}

	[Theory]
	[InlineData(true, "Failed")]
	[InlineData(false, null)]
	public async Task WhileThePageIsRenderedAhead_OnlyAServerVisibleKeyIsReadFromTheRequest(bool serverVisible, string? expected)
	{
		_runtime.Interactive = false;
		UiPreferenceKey<Filter> key = new("workflow", "filter", PreferenceContext.Default.Filter, serverVisible);
		UiBrowserPreferenceStore store = new(_runtime, new SentCookies(STORAGE_KEY, """{"Status":"Failed","Take":20}"""));

		Assert.Equal(expected, (await store.GetAsync(key, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true))?.Status);
	}

	[Fact]
	public async Task WhatOneScopeHolds_DoesNotReachAnother()
	{
		_runtime.Interactive = false;
		UiBrowserPreferenceStore first = new(_runtime);
		UiBrowserPreferenceStore second = new(_runtime);

		await first.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(await second.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AChangeInAnotherTab_RaisesChangedAndIsReadAfresh()
	{
		UiBrowserPreferenceStore store = new(_runtime);
		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		List<(string, string, bool, bool)> changes = Record(store);
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Running","Take":5}""");

		store.ReportStorageChange(STORAGE_KEY, removed: false);

		Assert.Equal([("workflow", "filter", false, true)], changes);
		Assert.Equal(new Filter("Running", 5), await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal("ui.pref.", Assert.Single(_script.Invocations["watchStorage"]).Arguments[1]);
	}

	[Theory]
	[InlineData(STORAGE_KEY)]
	[InlineData(null)]
	public async Task ARemovalInAnotherTab_RaisesChanged(string? reported)
	{
		UiBrowserPreferenceStore store = new(_runtime);
		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		List<(string, string, bool, bool)> changes = Record(store);

		store.ReportStorageChange(reported, removed: true);

		Assert.Equal([("workflow", "filter", true, true)], changes);
		Assert.Null(await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task Disposing_StopsFollowingOtherTabs()
	{
		BunitJSModuleInterop watcher = _script.SetupModule("watchStorage", _ => true);
		watcher.Mode = JSRuntimeMode.Loose;
		UiBrowserPreferenceStore store = new(_runtime);
		await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		await store.DisposeAsync().ConfigureAwait(true);

		Assert.Single(watcher.Invocations["dispose"]);
	}

	[Fact]
	public async Task AServerVisibleKey_IsAlsoKeptInItsCookie()
	{
		UiBrowserPreferenceStore store = new(_runtime);

		await store.SetAsync(_visible, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([STORAGE_KEY, """{"Status":"Failed","Take":20}"""], Assert.Single(_script.Invocations["writeCookie"]).Arguments);

		await store.RemoveAsync(_visible, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([STORAGE_KEY], Assert.Single(_script.Invocations["removeCookie"]).Arguments);
		Assert.Equal(["removeStorage", "removeCookie"], _script.Invocations.TakeLast(2).Select(static invocation => invocation.Identifier));
	}

	[Fact]
	public async Task AStoredValueWhoseCookieIsGone_GetsItsCookieBack()
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Failed","Take":20}""");
		UiBrowserPreferenceStore store = new(_runtime);

		await store.GetAsync(_visible, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal([STORAGE_KEY, """{"Status":"Failed","Take":20}"""], Assert.Single(_script.Invocations["writeCookie"]).Arguments);
	}

	[Fact]
	public async Task AnyOtherKey_NeverTouchesACookie()
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Failed","Take":20}""");
		UiBrowserPreferenceStore store = new(_runtime);

		await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await store.RemoveAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.DoesNotContain(_script.Invocations, static invocation => invocation.Identifier.EndsWith("Cookie", StringComparison.Ordinal));
	}

	// The second is short enough as JSON, and too long once its spaces are percent-encoded.
	[Theory]
	[InlineData('a', 3100)]
	[InlineData(' ', 1100)]
	public async Task AValueTooLongForACookie_IsRefusedAndNothingIsKept(char character, int count)
	{
		UiBrowserPreferenceStore store = new(_runtime);
		List<(string, string, bool, bool)> changes = Record(store);

		await Assert.ThrowsAsync<ArgumentException>(
			() => store.SetAsync(_visible, new Filter(new string(character, count), 1), Xunit.TestContext.Current.CancellationToken).AsTask()).ConfigureAwait(true);

		Assert.Empty(changes);
		Assert.Empty(JSInterop.Invocations);
		Assert.Null(await store.GetAsync(_visible, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AKeyThatIsNotServerVisible_HasNoSuchLimit()
	{
		UiBrowserPreferenceStore store = new(_runtime);

		await store.SetAsync(_filter, new Filter(new string('a', 3100), 1), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Single(_script.Invocations["writeStorage"]);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("not json")]
	public async Task WhenStorageHoldsNothingReadable_TheCookieAnswers(string? stored)
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult(stored);
		_script.Setup<string?>("readCookie", STORAGE_KEY).SetResult("""{"Status":"Running","Take":5}""");
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.Equal(new Filter("Running", 5), await store.GetAsync(_visible, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(_script.Invocations["writeCookie"]);
	}

	[Fact]
	public async Task WhenStorageAndCookieDiffer_StorageWinsAndTheCookieIsRewritten()
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Failed","Take":20}""");
		_script.Setup<string?>("readCookie", STORAGE_KEY).SetResult("""{"Status":"Running","Take":5}""");
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.Equal(new Filter("Failed", 20), await store.GetAsync(_visible, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal([STORAGE_KEY, """{"Status":"Failed","Take":20}"""], Assert.Single(_script.Invocations["writeCookie"]).Arguments);
	}

	[Fact]
	public async Task WhenStorageAndCookieAgree_NothingIsWritten()
	{
		_script.Setup<string?>("readStorage", STORAGE_KEY).SetResult("""{"Status":"Failed","Take":20}""");
		_script.Setup<string?>("readCookie", STORAGE_KEY).SetResult("""{"Status":"Failed","Take":20}""");
		UiBrowserPreferenceStore store = new(_runtime);

		await store.GetAsync(_visible, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Empty(_script.Invocations["writeCookie"]);
	}

	// The script answers whether the browser took a value; blocked and full storage both refuse it.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TrySet_TellsWhetherTheBrowserKeptTheValue(bool kept)
	{
		_script.Setup<bool>("writeStorage", static _ => true).SetResult(kept);
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.Equal(kept, await store.TrySetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));

		// Refused or not, the value holds for the scope.
		Assert.Equal(new Filter("Failed", 20), await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task Set_DoesNotThrowWhenTheBrowserRefusesTheValue()
	{
		_script.Setup<bool>("writeStorage", static _ => true).SetResult(false);
		UiBrowserPreferenceStore store = new(_runtime);

		await store.SetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(new Filter("Failed", 20), await store.GetAsync(_filter, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task IsAvailable_TellsWhetherTheBrowserLetsItsStorageBeRead(bool readable)
	{
		_script.Setup<bool>("isStorageAvailable").SetResult(readable);
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.Equal(readable, await store.IsAvailableAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	// With no browser to ask, nothing is kept, but nothing says that the storage is blocked either.
	[Fact]
	public async Task WhileThePageIsRenderedAhead_NothingIsKept_AndNothingSaysTheStorageIsBlocked()
	{
		_runtime.Interactive = false;
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.False(await store.TrySetAsync(_filter, new Filter("Failed", 20), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.True(await store.IsAvailableAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	public async Task AQuestionTheScriptFailsOn_DoesNotSayThatTheStorageIsBlocked()
	{
		_script.Setup<bool>("isStorageAvailable").SetException(new JSException("The script failed."));
		UiBrowserPreferenceStore store = new(_runtime);

		Assert.True(await store.IsAvailableAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	private static List<(string, string, bool, bool)> Record(UiBrowserPreferenceStore store)
	{
		List<(string, string, bool, bool)> changes = [];
		store.Changed += (_, change) => changes.Add((change.Namespace, change.Name, change.Removed, change.External));
		return changes;
	}

	[JsonSerializable(typeof(Filter))]
	private sealed partial class PreferenceContext : JsonSerializerContext;

	private sealed record Filter(string Status, int Take);

	private sealed class SentCookies(string name, string value) : IUiRequestPreferences
	{
		public string? GetPreference(string requested) => string.Equals(requested, name, StringComparison.Ordinal) ? value : null;
	}

	// Refuses like the runtime of a page that is only rendered ahead, until the test says the page is interactive.
	private sealed class SwitchableRuntime(IJSRuntime browser) : IJSRuntime
	{
		public bool Interactive { get; set; } = true;

		public int Calls { get; private set; }

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
			=> InvokeAsync<TValue>(identifier, CancellationToken.None, args);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
		{
			Calls++;

			return Interactive
				? browser.InvokeAsync<TValue>(identifier, cancellationToken, args)
				: throw new InvalidOperationException("JavaScript interop calls cannot be issued at this time.");
		}
	}
}
