// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Renders <see cref="EntityListPage"/> against a <see cref="FakeWorkflowApiClient"/>: its success, empty and error
/// states, the unparseable-id edge case, the filters kept in the address and loading more.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntityListPageTests : WorkflowUiTestContext
{
	private const string CHECK_FAILED = "Could not check your permissions (503).";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EntitiesFromTheApi_RenderOneRowEach()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse
		{
			Entities = [SampleEntity("@counter@a", "counter", "a"), SampleEntity("@counter@b", "counter", "b")],
		});

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Equal(2, cut.FindAll("tbody tr").Count);
		Assert.Contains("@counter@a", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("@counter@b", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NoEntities_RendersTheEmptyStateMessage()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Contains("No entities found.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnApiError_RendersTheErrorAlert()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.NotFound<EntityPageResponse>();

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Contains("Could not load entities (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AParseableEntity_LinksToItsDetailPage()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@a", "counter", "a")] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		IElement link = cut.Find("tbody a");
		Assert.Equal("workflow/hubs/default/entities/counter/a", link.GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityWithASlashInItsKey_KeepsTheSlashUnescapedInTheLink()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@a/b", "counter", "a/b")] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		IElement link = cut.Find("tbody a");
		Assert.Equal("workflow/hubs/default/entities/counter/a/b", link.GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityKeyWithReservedCharacters_IsEscapedSegmentBySegmentInTheLink()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@a b#1/c?d", "counter", "a b#1/c?d")] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		IElement link = cut.Find("tbody a");
		Assert.Equal("workflow/hubs/default/entities/counter/a%20b%231/c%3Fd", link.GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityWithoutAKeyInAHubThatNeedsEscaping_KeepsTheTrailingSlashBelowTheEscapedHub()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "a b#1" }] });
		Services.GetRequiredService<WorkflowHubSelection>().Select("a b#1");
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@", "counter", string.Empty)] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Equal("workflow/hubs/a%20b%231/entities/counter/", cut.Find("tbody a").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheCleanupButton_LinksToTheCleanupOfTheHub()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Equal("workflow/hubs/default/entities/cleanup", cut.FindAll("a").Single(static link => link.TextContent.Trim() == "Cleanup scan").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnparseableEntity_RendersPlainTextWithNoLink()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("bad-id", null, null)] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Contains("bad-id", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("tbody a"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ALockedEntity_RendersTheLockIndicator()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse
		{
			Entities = [SampleEntity("@counter@a", "counter", "a") with { LockedBy = "@caller@1" }],
		});

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Contains("Locked by @caller@1", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnlockedEntity_RendersNoLockIndicator()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@a", "counter", "a")] });

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.DoesNotContain("Locked by", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ASecondPage_IsLoadedAfterTheFirst()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse
		{
			Entities = [SampleEntity("@counter@a", "counter", "a")],
			ContinuationToken = "next",
		});
		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@b", "counter", "b")] });
		cut.Find(".ui-load-more button").Click();

		Assert.Equal("next", ApiClient.LastListEntitiesCall!.Value.ContinuationToken);
		Assert.Equal(2, cut.FindAll("tbody tr").Count);
		Assert.Empty(cut.FindAll(".ui-load-more"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheFiltersOfTheAddress_ReachTheApiCall()
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo("?prefix=%40counter%40&locked=true");

		Render<EntityListPage>();

		Assert.Equal("@counter@", ApiClient.LastListEntitiesCall!.Value.InstanceIdStartsWith);
		Assert.True(ApiClient.LastListEntitiesCall.Value.LockedOnly);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SearchingByPrefix_PutsItIntoTheAddress()
	{
		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		cut.Find("[data-testid=wf-entity-prefix]").Input("@cart@");
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Equal("@cart@", ApiClient.LastListEntitiesCall!.Value.InstanceIdStartsWith));
		Assert.EndsWith("prefix=@cart@", Uri.UnescapeDataString(Services.GetRequiredService<NavigationManager>().Uri), StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PickingALockState_PutsItIntoTheAddress()
	{
		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		cut.Find("[data-testid=wf-entity-lock]").Click();
		cut.Find("[data-testid=wf-entity-lock-option-true]").Click();
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.True(ApiClient.LastListEntitiesCall!.Value.LockedOnly));
		Assert.EndsWith("locked=true", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHubThatRefusesTheUser_ShowsTheHubNotAvailableViewAndSendsNoPageRequest(HttpStatusCode status)
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Equal("Task hub not available", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Equal(["hubs", "entrypoint:default"], ApiClient.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenThePermissionsCannotBeRead_TheListIsShownWithTheMessageAndNoTotal()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);
		ApiClient.ListEntitiesResponse = WithTotal(new EntityPageResponse { Entities = [SampleEntity("@counter@a", "counter", "a")] }, 7);

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		Assert.Contains(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
		Assert.Contains("@counter@a", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-total"));
	}

	[Theory]
	[InlineData("Refresh")]
	[InlineData("Try again")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReloadingAfterAFailedCheck_ReadsThePermissionsAgain_AndAsksForTheTotal(string button)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);
		ApiClient.ListEntitiesResponse = WithTotal(new EntityPageResponse { Entities = [SampleEntity("@counter@a", "counter", "a")] }, 7);
		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();
		Assert.Empty(cut.FindAll(".wf-total"));

		OfferFeatures([WorkflowApiFeatureNames.ENTITY_QUERY, WorkflowApiFeatureNames.ENTITY_COUNT]);
		cut.FindAll("button").Single(candidate => candidate.TextContent.Contains(button, StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Equal(["7 entities"], cut.FindAll(".wf-total").Select(static total => total.TextContent.Trim())));
		Assert.Equal(true, ApiClient.LastListEntitiesIncludeTotal);
		Assert.DoesNotContain(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void LoadingMoreAfterAFailedCheck_DoesNotReadThePermissionsAgain()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@a", "counter", "a")], ContinuationToken = "next" });
		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();
		int lookups = ApiClient.Calls.Count(static call => call.StartsWith("entrypoint:", StringComparison.Ordinal));

		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [SampleEntity("@counter@b", "counter", "b")] });
		cut.Find(".ui-load-more button").Click();

		Assert.Equal(2, cut.FindAll("tbody tr").Count);
		Assert.Equal(lookups, ApiClient.Calls.Count(static call => call.StartsWith("entrypoint:", StringComparison.Ordinal)));
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<EntityPageResponse> WithTotal(EntityPageResponse page, long total)
	{
		HttpResponseMessage message = new(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() };
		message.Headers.Add("X-Total-Count", total.ToString(CultureInfo.InvariantCulture));

		return new(message, page, new RefitSettings());
	}

	private static EntityResponse SampleEntity(string instanceId, string? name, string? key) => new()
	{
		InstanceId = instanceId,
		Name = name,
		Key = key,
		LastModifiedTime = DateTimeOffset.UtcNow,
	};
}
