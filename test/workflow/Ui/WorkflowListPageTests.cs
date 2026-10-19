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
/// Renders <see cref="WorkflowListPage"/> against a <see cref="FakeWorkflowApiClient"/>: its success, empty and error
/// states, the filters kept in the address, the total, loading more and the purge of selected instances.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowListPageTests : WorkflowUiTestContext
{
	private const string CHECK_FAILED = "Could not check your permissions (503).";

	[Theory]
	[InlineData("created-from", "Created from")]
	[InlineData("created-to", "Created before")]
	[InlineData("completed-from", "Completed from")]
	[InlineData("completed-to", "Completed before")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ATimeFilter_SaysWhetherItsBoundIsIncluded(string field, string label)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY]);

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.WaitForAssertion(() =>
		{
			string id = cut.Find($"[data-testid=wf-filter-{field}]").Id!;
			Assert.Equal(label, cut.Find($"label[for='{id}']").TextContent);
		});
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void InstancesFromTheApi_RenderOneRowEach()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances = [SampleInstance("i-1"), SampleInstance("i-2")],
		});

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Equal(2, cut.FindAll("tbody tr").Count);
		Assert.Contains("i-1", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("i-2", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NoInstances_RendersTheEmptyStateMessage()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Contains("No workflow instances found.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnApiError_RendersTheErrorAlert()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.NotFound<WorkflowPageResponse>();

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Contains("Could not load workflows (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EachRow_LinksToTheInstancesDetailPage()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		// Scoped to the table body: the page also links to the start page above it.
		IElement link = cut.Find("tbody a");
		Assert.Equal("workflow/hubs/default/instances/i-1", link.GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceIdWithReservedCharacters_IsEscapedInTheRowLink()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("a b#1")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Equal("workflow/hubs/default/instances/a%20b%231", cut.Find("tbody a").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceIdThatIsADotSegment_LinksToTheListFilteredByIt()
	{
		// A browser folds a dot segment out of a path, so such an id has no page of its own address.
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance(".."), SampleInstance("a/../b")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Equal(
			["workflow/hubs/default/instances?id=..", "workflow/hubs/default/instances?id=a%2F..%2Fb"],
			cut.FindAll("tbody a").Select(static link => link.GetAttribute("href")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheStartWorkflowButton_LinksToTheStartPage()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		IElement button = cut.Find("a");
		Assert.Equal("workflow/hubs/default/start", button.GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SearchingByNameAndTag_ForwardsBothFiltersAndResetsPaging()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		cut.Find("[data-testid=wf-filter-name]").Input("Sam");
		cut.Find("[data-testid=wf-filter-tag]").Input("env:prod");
		cut.Find("form").Submit();

		(string? namePrefix, string[]? runtimeStatus, string[]? tag, string? continuationToken) = ApiClient.LastListWorkflowsCall!.Value;
		Assert.Equal("Sam", namePrefix);
		Assert.Null(runtimeStatus);
		Assert.NotNull(tag);
		Assert.Equal(["env:prod"], tag);
		Assert.Null(continuationToken);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void APageWithAContinuationToken_ShowsALoadMoreButtonThatFetchesTheNextPage()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances = [SampleInstance("i-1")],
			ContinuationToken = "next-page",
		});

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		IElement loadMore = cut.FindAll("button").Single(button => string.Equals(button.TextContent.Trim(), "Load more", StringComparison.Ordinal));

		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-2")] });
		loadMore.Click();

		Assert.Equal("next-page", ApiClient.LastListWorkflowsCall!.Value.ContinuationToken);
		Assert.Equal(2, cut.FindAll("tbody tr").Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NoContinuationToken_ShowsNoLoadMoreButton()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.DoesNotContain(cut.FindAll("button"), button => string.Equals(button.TextContent.Trim(), "Load more", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheFiltersOfTheAddress_ReachTheApiCall()
	{
		Navigation.NavigateTo("?name=Order&id=ord-&status=failed&tag=env%3Aprod&createdFrom=2026-01-02T03%3A04%3A00Z&createdTo=2026-01-03T00%3A00%3A00Z");

		Render<WorkflowListPage>();

		(string? namePrefix, string[]? runtimeStatus, string[]? tag, _) = ApiClient.LastListWorkflowsCall!.Value;
		Assert.Equal("Order", namePrefix);
		Assert.Equal(["Failed"], runtimeStatus!);
		Assert.Equal(["env:prod"], tag!);
		Assert.Equal("ord-", ApiClient.LastListWorkflowsFilter!.Value.InstanceIdPrefix);
		Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 0, TimeSpan.Zero), ApiClient.LastListWorkflowsFilter.Value.CreatedTimeFrom);
		Assert.Equal(new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero), ApiClient.LastListWorkflowsFilter.Value.CreatedTimeTo);
		Assert.True(ApiClient.LastListWorkflowsFilter.Value.IncludeTotal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ApplyingTheFilters_PutsThemIntoTheAddressWithTimesInUtc()
	{
		TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("test+02", TimeSpan.FromHours(2), "UTC+2", "UTC+2");
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>(parameters => parameters.AddCascadingValue(BrowserTimeZone.CASCADE_NAME, zone));

		cut.Find("[data-testid=wf-filter-name]").Input("Order");
		cut.Find("[data-testid=wf-filter-created-from]").Input("2026-06-01T10:00");
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal(
			new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero),
			ApiClient.LastListWorkflowsFilter!.Value.CreatedTimeFrom));
		string address = Uri.UnescapeDataString(Navigation.Uri);
		Assert.Contains("name=Order", address, StringComparison.Ordinal);
		Assert.Contains("createdFrom=2026-06-01T08:00:00Z", address, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheTotalOfTheApi_IsShown()
	{
		ApiClient.ListWorkflowsResponse = WithTotal(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] }, 1234);

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Equal("1234 instances", cut.Find(".wf-total").TextContent.Trim());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PurgingTheSelection_AsksFirstAndNamesTheFinishedInstancesOnly()
	{
		OfferPurge();
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances = [SampleInstance("done") with { Status = "Completed" }, SampleInstance("busy")],
		});
		ApiClient.PurgeWorkflowsResponse = FakeWorkflowApiClient.Ok(new PurgeResponse { DeletedInstanceCount = 1 });
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.Find("[data-testid=record-select-all]").Click();
		cut.FindAll("button").Single(button => button.TextContent.Contains("Purge selected", StringComparison.Ordinal)).Click();
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("purge-many:", StringComparison.Ordinal));
		dialogHost.FindAll("button").Single(button => string.Equals(button.TextContent.Trim(), "Purge", StringComparison.Ordinal)).Click();

		PurgeWorkflowsRequest request = ApiClient.LastPurgeWorkflowsRequest!;
		Assert.Equal(["done"], request.InstanceIds!);
		Assert.Equal(["Completed", "Failed", "Canceled", "Terminated"], request.RuntimeStatus);
		Assert.Equal(DateTimeOffset.UnixEpoch, request.CreatedTimeFrom);
		Assert.Null(request.CreatedTimeTo);
		Assert.Null(request.Limit);
		cut.WaitForAssertion(() => Assert.Contains("Purged 1 instance(s).", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithoutThePurgeFeature_NothingCanBeSelected()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Empty(cut.FindAll("[role=checkbox]"));
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHubThatRefusesTheUser_ShowsTheHubNotAvailableViewAndSendsNoPageRequest(HttpStatusCode status)
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Equal("Task hub not available", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Equal(["hubs", "entrypoint:default"], ApiClient.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenThePermissionsCannotBeRead_TheListIsShownWithTheMessageAndNothingToSelect()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Contains(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
		Assert.Contains("i-1", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("[role=checkbox]"));
		Assert.Empty(cut.FindAll(".wf-order"));
	}

	[Theory]
	[InlineData("Refresh")]
	[InlineData("Try again")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReloadingAfterAFailedCheck_ReadsThePermissionsAgain_AndOffersTheControlsTheyGrant(string button)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		Assert.Empty(cut.FindAll("[role=checkbox]"));

		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_PURGE, WorkflowApiFeatureNames.WORKFLOW_QUERY]);
		cut.FindAll("button").Single(candidate => candidate.TextContent.Contains(button, StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=checkbox]")));
		Assert.NotEmpty(cut.FindAll(".wf-order"));
		Assert.DoesNotContain(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LoadingMoreAfterAFailedCheck_DoesNotReadThePermissionsAgain()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")], ContinuationToken = "next-page" });
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		int lookups = ApiClient.Calls.Count(static call => call.StartsWith("entrypoint:", StringComparison.Ordinal));

		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-2")] });
		cut.FindAll("button").Single(button => string.Equals(button.TextContent.Trim(), "Load more", StringComparison.Ordinal)).Click();

		Assert.Equal(2, cut.FindAll("tbody tr").Count);
		Assert.Equal(lookups, ApiClient.Calls.Count(static call => call.StartsWith("entrypoint:", StringComparison.Ordinal)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhereTheApiKnowsHiddenInstances_TheCheckIsOfferedOff()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		IElement check = cut.Find("[data-testid=wf-show-hidden]");
		Assert.Equal("false", check.GetAttribute("aria-checked"));
		// A button of another type would submit the form of the filters as well.
		Assert.Equal("button", check.GetAttribute("type"));
		Assert.Contains("Show hidden", cut.Find("form").TextContent, StringComparison.Ordinal);
		Assert.Null(ApiClient.LastListWorkflowsIncludeHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CheckingShowHidden_PutsItIntoTheAddressAndAsksForThem_AndUncheckingTakesItOut()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		cut.Find("[data-testid=wf-show-hidden]").Click();

		cut.WaitForAssertion(() => Assert.True(ApiClient.LastListWorkflowsIncludeHidden));
		Assert.EndsWith("?showHidden=true", Navigation.Uri, StringComparison.Ordinal);
		cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=wf-show-hidden]").GetAttribute("aria-checked")));

		cut.Find("[data-testid=wf-show-hidden]").Click();

		cut.WaitForAssertion(() => Assert.Null(ApiClient.LastListWorkflowsIncludeHidden));
		Assert.DoesNotContain("showHidden", Navigation.Uri, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnAddressThatShowsHiddenInstances_ChecksTheBoxAndAsksForThem()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		Navigation.NavigateTo("?showHidden=true");

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Equal("true", cut.Find("[data-testid=wf-show-hidden]").GetAttribute("aria-checked"));
		Assert.True(ApiClient.LastListWorkflowsIncludeHidden);
		Assert.True(ApiClient.LastListWorkflowsFilter!.Value.IncludeTotal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhereTheApiDoesNotKnowHiddenInstances_NothingIsOfferedAndNothingAsked_WhateverTheAddressSays()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [SampleInstance("i-1")] });
		Navigation.NavigateTo("?showHidden=true");

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Empty(cut.FindAll("[data-testid=wf-show-hidden]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-hidden-badge]"));
		Assert.Null(ApiClient.LastListWorkflowsIncludeHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void OnlyAHiddenRow_IsMarked()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances = [SampleInstance("shown"), SampleInstance("kept-out") with { IsHidden = true }],
		});
		Navigation.NavigateTo("?showHidden=true");

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		IElement badge = Assert.Single(cut.FindAll("[data-testid=wf-hidden-badge]"));
		Assert.Equal("Hidden", badge.TextContent.Trim());
		Assert.Contains("kept-out", badge.Closest("tr")!.TextContent, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true, "", "No workflow instances found. Hidden instances, including most sub-workflows, are not listed.")]
	[InlineData(true, "?id=child", "No workflow instances match these filters. Hidden instances, including most sub-workflows, are not listed.")]
	[InlineData(true, "?showHidden=true", "No workflow instances found.")]
	[InlineData(false, "", "No workflow instances found.")]
	[InlineData(false, "?showHidden=true", "No workflow instances found.")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEmptyList_SaysThatHiddenInstancesAreNotListed_WhereTheApiKnowsThem(bool offered, string query, string expected)
	{
		ArgumentNullException.ThrowIfNull(query);
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKFLOW_HIDDEN] : []);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [] });
		if (query.Length > 0)
		{
			Navigation.NavigateTo(query);
		}

		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();

		Assert.Contains(expected, cut.Markup, StringComparison.Ordinal);
		Assert.Equal(offered && !query.Contains("showHidden", StringComparison.Ordinal), cut.Markup.Contains("are not listed", StringComparison.Ordinal));
	}

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private void OfferPurge() => ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
	{
		TaskHub = "default",
		Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_PURGE] = true },
		Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
	});

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<WorkflowPageResponse> WithTotal(WorkflowPageResponse page, long total)
	{
		HttpResponseMessage message = new(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() };
		message.Headers.Add("X-Total-Count", total.ToString(CultureInfo.InvariantCulture));

		return new(message, page, new RefitSettings());
	}

	private static WorkflowInstanceResponse SampleInstance(string instanceId) => new()
	{
		InstanceId = instanceId,
		Name = "Sample",
		Status = "Running",
		CreatedTime = DateTimeOffset.UtcNow,
		LastUpdatedTime = DateTimeOffset.UtcNow,
	};
}
