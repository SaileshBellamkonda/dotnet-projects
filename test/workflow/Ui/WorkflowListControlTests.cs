// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what the list of instances offers only with its feature and permission: the order, the completion times and
/// the control of several instances at once.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowListControlTests : WorkflowUiTestContext
{
	private const string ORDER = "workflow.instance-order";

	private readonly FakeUiPreferenceStore _preferences = new();

	/// <summary>Gives the user preferences the test can look into.</summary>
	public WorkflowListControlTests() => Services.AddScoped<IUiPreferenceStore>(_ => _preferences);

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	[Fact]
	public void WithoutTheQueryFeature_NoOrderAndNoCompletionTimeIsOffered()
	{
		OfferFeatures([]);
		Instances(("i-1", "Running"));

		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		Assert.DoesNotContain("Completed from", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-order"));
		Assert.Empty(cut.FindAll(".ui-sort-button"));
		Assert.Null(ApiClient.LastListWorkflowsFilter!.Value.Sort);
	}

	[Fact]
	public void WithoutThePermissionToList_ThePageIsRefused_AndNoListIsAsked()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY], WorkflowApiPolicyNames.WORKFLOWS_LIST);
		Instances(("i-1", "Running"));

		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		Assert.Contains("Access denied", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-order"));
		Assert.Null(ApiClient.LastListWorkflowsFilter);
	}

	[Fact]
	public void TheOrderAndCompletionTimesOfTheAddress_ReachTheApi()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Completed"));
		Navigation.NavigateTo("?completedFrom=2026-01-02T03%3A04%3A00Z&completedTo=2026-01-03T00%3A00%3A00Z&sort=createdDesc");

		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		Assert.Contains("Completed from", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero), ApiClient.LastListWorkflowsFilter!.Value.CompletedTimeFrom);
		Assert.Equal(new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero), ApiClient.LastCompletedTimeTo);
		Assert.Equal("createdDesc", ApiClient.LastListWorkflowsFilter.Value.Sort);
		Assert.Equal("descending", cut.Find(".ui-sort-button").ParentElement!.GetAttribute("aria-sort"));
	}

	[Fact]
	public void TheCreatedHeading_PutsTheOrderIntoTheAddressAndReadsAnew()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Running"));
		IRenderedComponent<WorkflowListPage> cut = RenderPage();
		Assert.Equal("createdDesc", ApiClient.LastListWorkflowsFilter!.Value.Sort);

		cut.Find(".ui-sort-button").Click();

		cut.WaitForAssertion(() => Assert.Null(ApiClient.LastListWorkflowsFilter!.Value.Sort));
		Assert.Contains("sort=createdAsc", Navigation.Uri, StringComparison.Ordinal);

		cut.Find(".ui-sort-button").Click();

		cut.WaitForAssertion(() => Assert.Equal("createdDesc", ApiClient.LastListWorkflowsFilter!.Value.Sort));
		Assert.Contains("sort=createdDesc", Navigation.Uri, StringComparison.Ordinal);
	}

	[Fact]
	public void WithNoOrderChosen_TheNewestComeFirst_AndTheAddressStaysAsItIs()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Running"));

		IRenderedComponent<WorkflowListPage> cut = RenderPage();
		cut.Find("form").Submit();

		Assert.Equal("createdDesc", ApiClient.LastListWorkflowsFilter!.Value.Sort);
		Assert.Equal("descending", cut.Find(".ui-sort-button").ParentElement!.GetAttribute("aria-sort"));
		Assert.Contains("Newest first", cut.Find("[data-testid=wf-filter-order]").TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain("sort=", Navigation.Uri, StringComparison.Ordinal);
		Assert.Empty(_preferences.Writes);
	}

	[Fact]
	public void AnOrderPickedInTheFilters_IsRemembered()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Running"));
		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		cut.Find("[data-testid=wf-filter-order]").Click();
		cut.Find("[data-testid=wf-order-option-createdAsc]").Click();
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Null(ApiClient.LastListWorkflowsFilter!.Value.Sort));
		Assert.Contains("sort=createdAsc", Navigation.Uri, StringComparison.Ordinal);
		Assert.Equal((ORDER, "\"createdAsc\""), Assert.Single(_preferences.Writes));
	}

	[Theory]
	[InlineData("createdAsc", null, "ascending")]
	[InlineData("createdDesc", "createdDesc", "descending")]
	[InlineData("sideways", "createdDesc", "descending")]
	public void TheRememberedOrder_IsUsedWhereTheAddressNamesNone(string remembered, string? sent, string shown)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Running"));
		_preferences.Values[ORDER] = $"\"{remembered}\"";

		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		// Read before the first load, so that no list in another order is shown first.
		Assert.Single(ApiClient.Calls, static call => call.StartsWith("list:", StringComparison.Ordinal));
		Assert.Equal(sent, ApiClient.LastListWorkflowsFilter!.Value.Sort);
		Assert.Equal(shown, cut.Find(".ui-sort-button").ParentElement!.GetAttribute("aria-sort"));
	}

	[Fact]
	public void TheOrderOfALink_WinsOverTheRememberedOne_AndIsNotRemembered()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Running"));
		_preferences.Values[ORDER] = "\"createdDesc\"";
		Navigation.NavigateTo("?sort=createdAsc");

		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		Assert.Null(ApiClient.LastListWorkflowsFilter!.Value.Sort);
		Assert.Equal("ascending", cut.Find(".ui-sort-button").ParentElement!.GetAttribute("aria-sort"));
		Assert.Empty(_preferences.Writes);
	}

	[Fact]
	public void PreferencesThatCannotBeRead_LeaveTheNewestFirst()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		Instances(("i-1", "Running"));
		_preferences.FailReads = true;

		RenderPage();

		Assert.Equal("createdDesc", ApiClient.LastListWorkflowsFilter!.Value.Sort);
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void WithoutTheBulkControlFeatureOrPermission_NoControlActionIsOffered(bool offered, bool authorized)
	{
		string[] features = offered
			? [WorkflowApiFeatureNames.WORKFLOW_PURGE, WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL, WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME]
			: [WorkflowApiFeatureNames.WORKFLOW_PURGE, WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME];
		OfferFeatures(features, authorized ? [] : [WorkflowApiPolicyNames.WORKFLOWS_CONTROL]);
		Instances(("i-1", "Running"));
		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		// The purge keeps the rows selectable, so the bar is there with nothing that controls.
		cut.Find("[data-testid=record-select-all]").Click();

		Assert.Equal(["Purge selected", "Clear selection"], BulkButtons(cut));
	}

	[Fact]
	public void WithoutTheSuspendResumeFeature_OnlyTerminateIsOffered()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL]);
		Instances(("i-1", "Running"));
		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		cut.Find("[data-testid=record-select-all]").Click();

		Assert.Equal(["Terminate selected", "Clear selection"], BulkButtons(cut));
	}

	[Fact]
	public void TerminatingTheSelection_AsksFirstAndReportsWhatWasNotChanged()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL, WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME]);
		Instances(("busy", "Running"), ("gone", "Pending"), ("done", "Completed"));
		ApiClient.BulkControlResponse = FakeWorkflowApiClient.Ok(new BulkControlResponse
		{
			Results =
			[
				new BulkControlResult { InstanceId = "busy", Outcome = "Accepted" },
				new BulkControlResult { InstanceId = "gone", Outcome = "NotFound" },
			],
		});
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		cut.Find("[data-testid=record-select-all]").Click();
		Button(cut, "Terminate selected").Click();
		Assert.Null(ApiClient.LastBulkControlRequest);
		dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Terminate").Click();

		cut.WaitForAssertion(() => Assert.Equal(["busy", "gone"], ApiClient.LastBulkControlRequest!.InstanceIds));
		Assert.Contains("terminate-many:default:busy,gone", ApiClient.Calls);
		cut.WaitForAssertion(() => Assert.Contains("Termination requested for 1 instance(s).", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("Not changed. Not found: gone.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ResumingInstancesThatAreNotSuspended_SendsNothing()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL, WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME]);
		Instances(("busy", "Running"));
		IRenderedComponent<WorkflowListPage> cut = RenderPage();

		cut.Find("[data-testid=record-select-all]").Click();
		Button(cut, "Resume selected").Click();

		Assert.Contains("None of the selected instances is suspended.", cut.Markup, StringComparison.Ordinal);
		Assert.Null(ApiClient.LastBulkControlRequest);
	}

	[Fact]
	public void ShowingHiddenInstances_KeepsTheOtherFiltersAndWhatIsTyped_UntilTheyAreCleared()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		Instances(("i-1", "Running"));
		Navigation.NavigateTo("?status=running");
		IRenderedComponent<WorkflowListPage> cut = RenderPage();
		cut.Find("[data-testid=wf-filter-name]").Input("Ord");

		cut.Find("[data-testid=wf-show-hidden]").Click();

		cut.WaitForAssertion(() => Assert.True(ApiClient.LastListWorkflowsIncludeHidden));
		Assert.Equal("Ord", ApiClient.LastListWorkflowsCall!.Value.NamePrefix);
		Assert.Equal(["Running"], ApiClient.LastListWorkflowsCall.Value.RuntimeStatus!);

		cut.Find("[data-testid=wf-filter-name]").Input("Order");
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal("Order", ApiClient.LastListWorkflowsCall!.Value.NamePrefix));
		Assert.True(ApiClient.LastListWorkflowsIncludeHidden);
		Assert.Contains("showHidden=true", Navigation.Uri, StringComparison.Ordinal);

		cut.Find("[data-testid=filter-clear]").Click();

		cut.WaitForAssertion(() => Assert.Null(ApiClient.LastListWorkflowsCall!.Value.NamePrefix));
		Assert.Null(ApiClient.LastListWorkflowsIncludeHidden);
		Assert.DoesNotContain("showHidden", Navigation.Uri, StringComparison.Ordinal);
		Assert.True(cut.Find("[data-testid=filter-clear]").HasAttribute("disabled"));
	}

	[Fact]
	public void CheckingShowHiddenWithATimeThatCannotBeRead_SaysSoAndTheNextSearchAppliesTheBox()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		Instances(("i-1", "Running"));
		IRenderedComponent<WorkflowListPage> cut = RenderPage();
		string address = Navigation.Uri;
		cut.Find("[data-testid=wf-filter-created-from]").Input("not a time");

		cut.Find("[data-testid=wf-show-hidden]").Click();

		Assert.Contains("A creation time is not a valid date and time.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("true", cut.Find("[data-testid=wf-show-hidden]").GetAttribute("aria-checked"));
		Assert.Equal(address, Navigation.Uri);
		Assert.Null(ApiClient.LastListWorkflowsIncludeHidden);

		cut.Find("[data-testid=wf-filter-created-from]").Input(string.Empty);
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.True(ApiClient.LastListWorkflowsIncludeHidden));
		Assert.Contains("showHidden=true", Navigation.Uri, StringComparison.Ordinal);
		Assert.Equal("true", cut.Find("[data-testid=wf-show-hidden]").GetAttribute("aria-checked"));
	}

	private IRenderedComponent<WorkflowListPage> RenderPage()
	{
		return Render<WorkflowListPage>();
	}

	private void Instances(params (string Id, string Status)[] instances)
		=> ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances =
			[
				.. instances.Select(static instance => new WorkflowInstanceResponse
				{
					InstanceId = instance.Id,
					Name = "Order",
					Status = instance.Status,
					CreatedTime = DateTimeOffset.UtcNow,
					LastUpdatedTime = DateTimeOffset.UtcNow,
				}),
			],
		});

	private static string[] BulkButtons(IRenderedComponent<WorkflowListPage> cut)
		=> [.. cut.FindAll(".ui-bulk-bar button").Select(static button => button.TextContent.Trim())];

	private static IElement Button(IRenderedComponent<WorkflowListPage> cut, string text)
		=> cut.FindAll("button").Single(button => button.TextContent.Trim() == text);
}
