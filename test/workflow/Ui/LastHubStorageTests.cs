// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Ui.Options;
using GoldBull.Workflow.Ui.Services;

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the hub a user last used, which is kept with the preferences, and the choice of the hub to start with.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LastHubStorageTests
{
	private readonly FakeUiPreferenceStore _store = new();

	[Fact]
	public async Task AHubThatWasWritten_IsRead()
	{
		ClaimsPrincipal user = Browser("alice");

		Assert.True(await LastHubStorage.TryWriteAsync(_store, user, "orders", Xunit.TestContext.Current.CancellationToken));

		Assert.Equal("orders", await LastHubStorage.TryReadAsync(_store, user, Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task NothingStored_ReadsAsNull()
		=> Assert.Null(await LastHubStorage.TryReadAsync(_store, Browser("alice"), Xunit.TestContext.Current.CancellationToken));

	[Fact]
	public async Task TwoUsers_GetTwoKeys()
	{
		await LastHubStorage.TryWriteAsync(_store, Browser("alice"), "orders", Xunit.TestContext.Current.CancellationToken);
		await LastHubStorage.TryWriteAsync(_store, Browser("bob"), "billing", Xunit.TestContext.Current.CancellationToken);

		Assert.Equal(2, _store.Values.Count);
		Assert.Equal("orders", await LastHubStorage.TryReadAsync(_store, Browser("alice"), Xunit.TestContext.Current.CancellationToken));
		Assert.Equal("billing", await LastHubStorage.TryReadAsync(_store, Browser("bob"), Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public void TheServersPrincipalAndTheBrowsersPrincipal_GetOneKey()
	{
		// The server holds the claims of the sign-in; the browser holds only the name and the roles.
		ClaimsPrincipal server = Principal(new Claim("sub", "subject-1"), new Claim("iss", "https://issuer"), new Claim(ClaimTypes.Name, "alice"), new Claim(ClaimTypes.Role, "admin"));
		ClaimsPrincipal browser = Browser("alice");

		UiPreferenceKey<string> serverKey = LastHubStorage.KeyFor(server)!;
		UiPreferenceKey<string> browserKey = LastHubStorage.KeyFor(browser)!;

		Assert.Equal(serverKey.Name, browserKey.Name);
		Assert.Equal(serverKey.CookieName, browserKey.CookieName);
	}

	[Fact]
	public void TheKey_IsAHashThatSpellsNoName_AndTheServerCanSeeIt()
	{
		UiPreferenceKey<string> key = LastHubStorage.KeyFor(Browser("alice"))!;

		Assert.Equal("workflow", key.Namespace);
		Assert.Matches("^last-hub-[0-9a-f]{32}$", key.Name);
		Assert.DoesNotContain("alice", key.CookieName, StringComparison.OrdinalIgnoreCase);
		Assert.True(key.ServerVisible);
	}

	[Fact]
	public async Task AUserWithoutAName_IsNotRemembered()
	{
		ClaimsPrincipal nameless = Principal(new Claim("sub", "subject-1"));

		Assert.Null(LastHubStorage.KeyFor(nameless));
		Assert.False(await LastHubStorage.TryWriteAsync(_store, nameless, "orders", Xunit.TestContext.Current.CancellationToken));
		Assert.Null(await LastHubStorage.TryReadAsync(_store, nameless, Xunit.TestContext.Current.CancellationToken));
		Assert.Empty(_store.Writes);
		Assert.Empty(_store.Reads);
	}

	[Fact]
	public async Task AnAnonymousUser_IsNotRemembered()
	{
		ClaimsPrincipal anonymous = new(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")]));

		Assert.Null(LastHubStorage.KeyFor(anonymous));
		Assert.False(await LastHubStorage.TryWriteAsync(_store, anonymous, "orders", Xunit.TestContext.Current.CancellationToken));
		Assert.Empty(_store.Writes);
	}

	[Theory]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("a\\b")]
	[InlineData("a\nb")]
	public async Task AnInvalidHub_IsNotWritten(string hub)
	{
		Assert.False(await LastHubStorage.TryWriteAsync(_store, Browser("alice"), hub, Xunit.TestContext.Current.CancellationToken));
		Assert.Empty(_store.Writes);
	}

	[Theory]
	[InlineData("\"..\"")]
	[InlineData("\"\"")]
	[InlineData("\"a/b\"")]
	[InlineData("123")]
	[InlineData("not json")]
	public async Task AStoredValueThatIsNoValidHub_ReadsAsNull(string json)
	{
		ClaimsPrincipal user = Browser("alice");
		UiPreferenceKey<string> key = LastHubStorage.KeyFor(user)!;
		_store.Values[$"{key.Namespace}.{key.Name}"] = json;

		Assert.Null(await LastHubStorage.TryReadAsync(_store, user, Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task AStoredValueOf256Characters_ReadsAsNull()
	{
		ClaimsPrincipal user = Browser("alice");
		UiPreferenceKey<string> key = LastHubStorage.KeyFor(user)!;
		_store.Values[$"{key.Namespace}.{key.Name}"] = "\"" + new string('h', 256) + "\"";

		Assert.Null(await LastHubStorage.TryReadAsync(_store, user, Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task AFailingStore_NeitherThrowsNorStores()
	{
		ClaimsPrincipal user = Browser("alice");
		_store.FailReads = true;
		_store.FailWrites = true;

		Assert.False(await LastHubStorage.TryWriteAsync(_store, user, "orders", Xunit.TestContext.Current.CancellationToken));
		Assert.Null(await LastHubStorage.TryReadAsync(_store, user, Xunit.TestContext.Current.CancellationToken));
		Assert.Empty(_store.Values);
	}

	[Fact]
	public async Task ACanceledRead_CountsAsNoHub()
	{
		using CancellationTokenSource canceled = new();
		await canceled.CancelAsync();

		Assert.Null(await LastHubStorage.TryReadAsync(_store, Browser("alice"), canceled.Token));
	}

	[Fact]
	public async Task NullArguments_AreRefused()
	{
		Assert.Throws<ArgumentNullException>(() => LastHubStorage.KeyFor(null!));
		await Assert.ThrowsAsync<ArgumentNullException>(() => LastHubStorage.TryReadAsync(null!, Browser("alice"), Xunit.TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentNullException>(() => LastHubStorage.TryReadAsync(_store, null!, Xunit.TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentNullException>(() => LastHubStorage.TryWriteAsync(_store, Browser("alice"), null!, Xunit.TestContext.Current.CancellationToken));
	}

	[Fact]
	public void ASelection_IsNoneUntilAHubIsSelected()
	{
		WorkflowHubSelection selection = Selection();

		Assert.False(selection.HasSelection);

		selection.Select("orders");

		Assert.True(selection.HasSelection);
		Assert.Equal("orders", selection.Current);
	}

	[Fact]
	public void SelectingTheConfiguredHub_IsASelectionToo_AndRaisesNothing()
	{
		WorkflowHubSelection selection = Selection();
		int raised = 0;
		selection.Changed += (_, _) => raised++;

		selection.Select("default");

		Assert.True(selection.HasSelection);
		Assert.Equal(0, raised);
	}

	private static WorkflowHubSelection Selection()
		=> new(Microsoft.Extensions.Options.Options.Create(new WorkflowUiOptions { DefaultTaskHub = "default" }));

	private static ClaimsPrincipal Browser(string name) => Principal(new Claim(ClaimTypes.Name, name));

	private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));
}
