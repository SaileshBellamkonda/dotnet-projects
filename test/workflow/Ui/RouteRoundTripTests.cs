// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Follows the links the list pages render through the real router, to prove an id holding reserved characters reaches
/// the detail page's API call unchanged.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RouteRoundTripTests : WorkflowUiTestContext
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceIdWithASpaceAndAHash_RoundTripsFromTheRowLinkToTheDetailPage()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances =
			[
				new WorkflowInstanceResponse
				{
					InstanceId = "a b#1",
					Name = "Sample",
					Status = "Running",
					CreatedTime = DateTimeOffset.UtcNow,
					LastUpdatedTime = DateTimeOffset.UtcNow,
				},
			],
		});

		string? href = Render<WorkflowListPage>().Find("tbody a").GetAttribute("href");
		Assert.NotNull(href);

		IRenderedComponent<Router> cut = this.RenderRoute(href);

		cut.WaitForAssertion(() => Assert.Contains("get:default:a b#1", ApiClient.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ShowingHiddenInstances_IsKeptOnTheWayBackFromAnInstance()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		WorkflowInstanceResponse instance = new()
		{
			InstanceId = "i-1",
			Name = "Sample",
			Status = "Running",
			IsHidden = true,
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		};
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [instance] });
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(instance);
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/instances?showHidden=true");
		string? href = Render<WorkflowListPage>().Find("tbody a").GetAttribute("href");
		Assert.NotNull(href);

		IRenderedComponent<Router> cut = this.RenderRoute(href);

		cut.WaitForAssertion(() => Assert.Equal("workflow/hubs/default/instances?showHidden=true", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceIdWithASlash_ReachesTheDetailPageWhole()
	{
		string href = Services.GetRequiredService<WorkflowUiUrls>().ForHub("default").Instance("orders/2026/7");

		IRenderedComponent<Router> cut = this.RenderRoute(href);

		cut.WaitForAssertion(() => Assert.Contains("get:default:orders/2026/7", ApiClient.Calls));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityKeyWithASpaceAHashAndASlash_RoundTripsFromTheRowLinkToTheDetailPage()
	{
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse
		{
			Entities =
			[
				new EntityResponse
				{
					InstanceId = "@counter@a b#1/c",
					Name = "counter",
					Key = "a b#1/c",
					LastModifiedTime = DateTimeOffset.UtcNow,
				},
			],
		});

		string? href = Render<EntityListPage>().Find("tbody a").GetAttribute("href");
		Assert.NotNull(href);

		IRenderedComponent<Router> cut = this.RenderRoute(href);

		cut.WaitForAssertion(() => Assert.Contains("entity:default:counter:a b#1/c", ApiClient.Calls));
	}
}
