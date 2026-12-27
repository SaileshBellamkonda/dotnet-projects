// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the saved filters of the list of instances: showing, saving, renaming and deleting one, whose filters they are,
/// preferences that are empty, corrupt or failing, and the filters kept before in the storage of the browser.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SavedFilterTests : WorkflowUiTestContext
{
	private const string READ = "localStorage.getItem";
	private const string REMOVE = "localStorage.removeItem";
	private const string TWO_FILTERS = """[{"name":"Failed orders","query":"name=Order&status=Failed"},{"name":"Prod","query":"tag=env%3Aprod"}]""";

	private readonly FakeUiPreferenceStore _preferences = new();

	/// <summary>Gives the list one instance to show, and the user preferences the test can look into.</summary>
	public SavedFilterTests()
	{
		Services.AddScoped<IUiPreferenceStore>(_ => _preferences);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances = [new WorkflowInstanceResponse { InstanceId = "i-1", Name = "Sample", Status = "Running", CreatedTime = DateTimeOffset.UnixEpoch, LastUpdatedTime = DateTimeOffset.UnixEpoch }],
		});
	}

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	[Fact]
	public void ASavedFilter_RestoresTheAddressAndTheApiCall()
	{
		Store(TWO_FILTERS);
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForElement(".wf-saved-apply");
		SavedFilter(cut, "Failed orders").Click();

		cut.WaitForAssertion(() => Assert.Equal("Order", ApiClient.LastListWorkflowsCall!.Value.NamePrefix));
		Assert.Equal(["Failed"], ApiClient.LastListWorkflowsCall!.Value.RuntimeStatus!);
		Assert.EndsWith("?name=Order&status=Failed", Navigation.Uri, StringComparison.Ordinal);
		cut.WaitForAssertion(() => Assert.Equal("true", SavedFilter(cut, "Failed orders").GetAttribute("aria-pressed")));
		Assert.Equal("false", SavedFilter(cut, "Prod").GetAttribute("aria-pressed"));
	}

	[Fact]
	public void ASavedFilterThatShowsHiddenInstances_RestoresTheChoice()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		Store("""[{"name":"With hidden","query":"showHidden=true"}]""");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForElement(".wf-saved-apply");
		SavedFilter(cut, "With hidden").Click();

		cut.WaitForAssertion(() => Assert.Equal("true", SavedFilter(cut, "With hidden").GetAttribute("aria-pressed")));
		Assert.EndsWith("?showHidden=true", Navigation.Uri, StringComparison.Ordinal);
		Assert.True(InstanceFilters.From(Navigation.Uri).ShowHidden);
		Assert.True(ApiClient.LastListWorkflowsIncludeHidden);
		Assert.Equal("true", cut.Find("[data-testid=wf-show-hidden]").GetAttribute("aria-checked"));
	}

	[Fact]
	public void SavingTheShownFilters_KeepsTheirQueryOnly()
	{
		Navigation.NavigateTo("?status=failed&tag=env%3Aprod&other=left-out");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Save(cut, "  Broken  ");

		cut.WaitForAssertion(() => Assert.Equal([("Broken", "status=Failed&tag=env%3Aprod")], Written()));
		Assert.Equal("Broken", cut.Find(".wf-saved-apply").TextContent);
		Assert.Empty(cut.FindAll(".wf-saved-form"));
	}

	[Fact]
	public void WithoutAFilter_ThereIsNothingToSave()
	{
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.True(Button(cut, "Save filter").HasAttribute("disabled")));
	}

	[Fact]
	public void SavingUnderAUsedName_SaysSoAndReplacesIt()
	{
		Store(TWO_FILTERS);
		Navigation.NavigateTo("?status=failed");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForElement(".wf-saved-apply");
		Button(cut, "Save filter").Click();
		cut.Find(".wf-saved-form input").Input("prod");

		Assert.Contains("A saved filter has this name.", cut.Markup, StringComparison.Ordinal);
		Assert.NotNull(Button(cut, "Replace"));

		cut.Find(".wf-saved-form").Submit();

		cut.WaitForAssertion(() => Assert.Equal([("Failed orders", "name=Order&status=Failed"), ("prod", "status=Failed")], Written()));
	}

	[Fact]
	public void Renaming_ChangesTheNameAndRefusesOneThatIsTaken()
	{
		Store(TWO_FILTERS);
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForElement(".wf-saved-apply");
		cut.Find("button[aria-label='Rename saved filter Prod']").Click();
		cut.Find(".wf-saved-form input").Input("failed ORDERS");
		cut.Find(".wf-saved-form").Submit();

		Assert.Contains("Another saved filter has that name.", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(_preferences.Writes);

		cut.Find(".wf-saved-form input").Input("Production");
		cut.Find(".wf-saved-form").Submit();

		cut.WaitForAssertion(() => Assert.Equal([("Failed orders", "name=Order&status=Failed"), ("Production", "tag=env%3Aprod")], Written()));
	}

	[Fact]
	public void Deleting_AsksFirst()
	{
		Store(TWO_FILTERS);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForElement(".wf-saved-apply");
		cut.Find("button[aria-label='Delete saved filter Prod']").Click();

		dialogHost.WaitForAssertion(() => Assert.Contains("Delete the saved filter 'Prod'?", dialogHost.Find("[role=dialog]").TextContent, StringComparison.Ordinal));
		Assert.Empty(_preferences.Writes);

		dialogHost.FindAll("button").Single(static button => string.Equals(button.TextContent.Trim(), "Delete", StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Equal([("Failed orders", "name=Order&status=Failed")], Written()));
		Assert.Single(cut.FindAll(".wf-saved-apply"));
	}

	[Fact]
	public void TheFilters_AreKeptPerUserAndHub_WithoutSpellingOutTheUser()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		Authorization.SetAuthorized("alice");
		Render<WorkflowListPage>().WaitForAssertion(() => Assert.Contains(PreferenceOf("alice"), _preferences.Reads));
		Authorization.SetAuthorized("bob");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		cut.WaitForAssertion(() => Assert.Contains(PreferenceOf("bob"), _preferences.Reads));

		// Another hub builds the screens anew, which read their own filters.
		Services.GetRequiredService<WorkflowHubSelection>().Select("other");
		cut.WaitForAssertion(() => Assert.Contains(PreferenceOf("bob", "other"), _preferences.Reads));

		// The scope of the page reads the last used hub of the user besides; only the preferences of the filters are counted here.
		List<string> names = [.. _preferences.Reads.Where(static name => name.StartsWith("workflow.filters-", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal)];
		Assert.Equal(3, names.Count);
		Assert.All(names, static name => Assert.Matches("^workflow\\.filters-[0-9a-f]{32}$", name));
		Assert.DoesNotContain(names, static name => name.Contains("alice", StringComparison.Ordinal) || name.Contains("bob", StringComparison.Ordinal));
	}

	[Fact]
	public void TwoUsersOrListsOrIssuers_HaveDifferentKeys_AndAUserNothingIdentifiesHasNone()
	{
		SavedFilterKeys alice = SavedFilterStorage.KeysFor(User("alice"), "instances", "default")!;
		SavedFilterKeys bob = SavedFilterStorage.KeysFor(User("bob"), "instances", "default")!;
		SavedFilterKeys otherList = SavedFilterStorage.KeysFor(User("alice"), "entities", "default")!;
		SavedFilterKeys otherIssuer = SavedFilterStorage.KeysFor(User("alice", new Claim("iss", "https://issuer.test")), "instances", "default")!;

		Assert.Equal(4, new HashSet<string>([alice.Preference.Name, bob.Preference.Name, otherList.Preference.Name, otherIssuer.Preference.Name], StringComparer.Ordinal).Count);
		Assert.NotEqual(alice.Legacy, bob.Legacy);
		Assert.StartsWith("goldbull.workflow.filters.v1:instances:default:", alice.Legacy, StringComparison.Ordinal);
		Assert.Null(SavedFilterStorage.KeysFor(new ClaimsPrincipal(new ClaimsIdentity()), "instances", "default"));
	}

	[Fact]
	public void FiltersKeptBefore_AreCarriedOverOnce_AndTheirKeyRemoved()
	{
		JSInterop.Setup<string?>(READ, static _ => true).SetResult(TWO_FILTERS);

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wf-saved-apply").Count));
		Assert.Equal([("Failed orders", "name=Order&status=Failed"), ("Prod", "tag=env%3Aprod")], Written());
		string legacy = SavedFilterStorage.KeysFor(User("operator"), "instances", "default")!.Legacy;
		Assert.Equal([legacy], Assert.Single(JSInterop.Invocations[READ]).Arguments);
		Assert.Equal([legacy], Assert.Single(JSInterop.Invocations[REMOVE]).Arguments);

		IRenderedComponent<WorkflowListPage> again = Render<WorkflowListPage>();

		again.WaitForAssertion(() => Assert.Equal(2, again.FindAll(".wf-saved-apply").Count));
		Assert.Single(JSInterop.Invocations[READ]);
	}

	[Fact]
	public void FiltersKeptBeforeThatTheStoreDoesNotTake_AreShownAndStayWhereTheyAre()
	{
		JSInterop.Setup<string?>(READ, static _ => true).SetResult(TWO_FILTERS);
		_preferences.FailWrites = true;

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wf-saved-apply").Count));
		Assert.Empty(JSInterop.Invocations[REMOVE]);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AStoreOfTheHost_IsTheOneUsed(bool registeredBefore)
	{
		ServiceCollection services = new();
		FakeUiPreferenceStore own = new();
		if (registeredBefore)
		{
			services.AddScoped<IUiPreferenceStore>(_ => own);
		}

		services.AddWorkflowUi(Configuration());
		if (!registeredBefore)
		{
			services.AddScoped<IUiPreferenceStore>(_ => own);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scope = provider.CreateScope();

		Assert.Same(own, scope.ServiceProvider.GetRequiredService<IUiPreferenceStore>());
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("{}")]
	[InlineData("null")]
	[InlineData("""[null,{"name":null,"query":"status=Failed"},{"name":"No query"},{"name":"","query":"status=Failed"}]""")]
	public void EmptyOrCorruptStorage_LeavesThePageWorking(string? stored)
	{
		// Neither the preferences nor the key used before hold anything usable.
		Store(stored);
		JSInterop.Setup<string?>(READ, static _ => true).SetResult(stored);
		Navigation.NavigateTo("?status=failed");

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.False(Button(cut, "Save filter").HasAttribute("disabled")));
		Assert.Empty(cut.FindAll(".wf-saved-apply"));
		Assert.Single(cut.FindAll("tbody tr"));
		Assert.Empty(_preferences.Writes);
		Assert.Empty(JSInterop.Invocations[REMOVE]);
	}

	[Fact]
	public void ThrowingStorage_SaysSoAndLeavesThePageWorking()
	{
		_preferences.FailReads = true;

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.Contains("Saved filters are not available in this browser.", cut.Markup, StringComparison.Ordinal));
		Assert.Single(cut.FindAll("tbody tr"));
		Assert.DoesNotContain(cut.FindAll("button"), static button => button.TextContent.Contains("Save filter", StringComparison.Ordinal));
	}

	[Fact]
	public void ABlockedStorageOfTheBrowser_HasNothingToCarryOver_AndSavingStillWorks()
	{
		JSInterop.Setup<string?>(READ, static _ => true).SetException(new JSException("The storage is blocked."));
		Navigation.NavigateTo("?status=failed");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Save(cut, "Broken");

		cut.WaitForAssertion(() => Assert.Equal([("Broken", "status=Failed")], Written()));
	}

	[Fact]
	public void AWriteTheStoreRefuses_KeepsTheFilterForTheVisit()
	{
		_preferences.FailWrites = true;
		Navigation.NavigateTo("?status=failed");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Save(cut, "Broken");

		cut.WaitForAssertion(() => Assert.Contains("The browser did not keep the change.", cut.Markup, StringComparison.Ordinal));
		Assert.Equal("Broken", cut.Find(".wf-saved-apply").TextContent);
	}

	// Full storage: the store reads, and tells that it did not keep what it was given.
	[Fact]
	public void AWriteAStoreSaysItDidNotKeep_IsTold()
	{
		Services.AddScoped<IUiPreferenceStore>(static _ => new RefusingUiPreferenceStore());
		Navigation.NavigateTo("?status=failed");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Save(cut, "Broken");

		cut.WaitForAssertion(() => Assert.Contains("The browser did not keep the change.", cut.Markup, StringComparison.Ordinal));
		Assert.Equal("Broken", cut.Find(".wf-saved-apply").TextContent);
	}

	[Fact]
	public void FiltersKeptBeforeThatAStoreSaysItDidNotKeep_AreShownAndStayWhereTheyAre()
	{
		Services.AddScoped<IUiPreferenceStore>(static _ => new RefusingUiPreferenceStore());
		JSInterop.Setup<string?>(READ, static _ => true).SetResult(TWO_FILTERS);

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wf-saved-apply").Count));
		Assert.Empty(JSInterop.Invocations[REMOVE]);
	}

	// Blocked storage: nothing can be saved, so the page says so in place of the filters.
	[Fact]
	public void AStoreThatSaysItsStorageCannotBeReached_IsTold()
	{
		Services.AddScoped<IUiPreferenceStore>(static _ => new RefusingUiPreferenceStore { Available = false });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() => Assert.Contains("Saved filters are not available in this browser.", cut.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain(cut.FindAll("button"), static button => button.TextContent.Contains("Save filter", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("save", "Save filter")]
	[InlineData("cancel", "Save filter")]
	[InlineData("rename", "Rename saved filter Production")]
	[InlineData("cancel-rename", "Rename saved filter Prod")]
	public void ClosingTheNameForm_PutsTheFocusOnWhatOpenedIt(string way, string opener)
	{
		ArgumentNullException.ThrowIfNull(way);
		// The script of the component library, which moves the focus to an element by its id.
		BunitJSModuleInterop script = JSInterop.SetupModule(static invocation => invocation.Arguments is [string path, ..]
			&& path.StartsWith("./_content/Lumeo/js/components.js", StringComparison.Ordinal));
		script.Mode = JSRuntimeMode.Loose;
		Store(TWO_FILTERS);
		Navigation.NavigateTo("?status=failed");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		cut.WaitForElement(".wf-saved-apply");

		if (way.EndsWith("rename", StringComparison.Ordinal))
		{
			cut.Find("button[aria-label='Rename saved filter Prod']").Click();
		}
		else
		{
			Button(cut, "Save filter").Click();
		}

		// The field takes the focus as it opens.
		Assert.True(cut.FindComponents<Lumeo.Input>().Single(static input => input.Markup.Contains("wf-saved-name", StringComparison.Ordinal)).Instance.AutoFocus);

		if (way.StartsWith("cancel", StringComparison.Ordinal))
		{
			Button(cut, "Cancel").Click();
		}
		else
		{
			cut.Find(".wf-saved-form input").Input(way == "rename" ? "Production" : "Broken");
			cut.Find(".wf-saved-form").Submit();
		}

		cut.WaitForAssertion(() =>
		{
			string id = (string)script.Invocations["focusElementById"].Single().Arguments[0]!;
			IElement target = cut.Find($"[id='{id}']");
			Assert.Equal(opener, target.GetAttribute("aria-label") ?? target.TextContent.Trim());
		});
	}

	[Theory]
	[InlineData("Failed orders", "?status=failed", TWO_FILTERS, "Prod")]
	[InlineData("Prod", "?status=failed", TWO_FILTERS, "Failed orders")]
	[InlineData("Prod", "?status=failed", """[{"name":"Prod","query":"tag=env%3Aprod"}]""", "Save filter")]
	[InlineData("Prod", "", """[{"name":"Prod","query":"tag=env%3Aprod"}]""", "Saved filters")]
	public void DeletingAFilter_PutsTheFocusOnWhatIsLeft(string deleted, string address, string stored, string expected)
	{
		BunitJSModuleInterop script = JSInterop.SetupModule(static invocation => invocation.Arguments is [string path, ..]
			&& path.StartsWith("./_content/Lumeo/js/components.js", StringComparison.Ordinal));
		script.Mode = JSRuntimeMode.Loose;
		Store(stored);
		Navigation.NavigateTo(address);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		cut.WaitForElement(".wf-saved-apply");

		cut.Find($"button[aria-label='Delete saved filter {deleted}']").Click();
		dialogHost.WaitForElement("[data-testid=confirm-ok]").Click();

		cut.WaitForAssertion(() =>
		{
			// The dialog moves the focus by the same script as it opens; what counts is where it goes last.
			string id = (string)script.Invocations["focusElementById"][^1].Arguments[0]!;
			IElement target = cut.Find($"[id='{id}']");
			Assert.Equal(expected, target.GetAttribute("aria-label") ?? target.TextContent.Trim());
		});
	}

	private static IElement Button(IRenderedComponent<WorkflowListPage> cut, string text)
		=> cut.FindAll("button").Single(button => string.Equals(button.TextContent.Trim(), text, StringComparison.Ordinal));

	private static IElement SavedFilter(IRenderedComponent<WorkflowListPage> cut, string name)
		=> cut.FindAll(".wf-saved-apply").Single(button => string.Equals(button.TextContent, name, StringComparison.Ordinal));

	private static void Save(IRenderedComponent<WorkflowListPage> cut, string name)
	{
		cut.WaitForAssertion(() => Assert.False(Button(cut, "Save filter").HasAttribute("disabled")));
		Button(cut, "Save filter").Click();
		cut.Find(".wf-saved-form input").Input(name);
		cut.Find(".wf-saved-form").Submit();
	}

	private static ClaimsPrincipal User(string name, params Claim[] claims)
		=> new(new ClaimsIdentity([new Claim(ClaimTypes.Name, name), .. claims], "test"));

	// The name under which the store notes the filters of the list of instances.
	private static string PreferenceOf(string user, string taskHub = "default")
		=> $"workflow.{SavedFilterStorage.KeysFor(User(user), "instances", taskHub)!.Preference.Name}";

	private void Store(string? text)
	{
		if (text is not null)
		{
			_preferences.Values[PreferenceOf("operator")] = text;
		}
	}

	// What the last write kept, ordered by name.
	private IEnumerable<(string Name, string Query)> Written()
	{
		using JsonDocument document = JsonDocument.Parse(_preferences.Writes.Last().Json);

		return
		[
			.. document.RootElement.EnumerateArray()
				.Select(static filter => (Name: filter.GetProperty("name").GetString()!, Query: filter.GetProperty("query").GetString()!))
				.OrderBy(static filter => filter.Name, StringComparer.Ordinal),
		];
	}
}
