// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui;

/// <summary>
/// What every screen does when the module is registered with a base path of its own: every link follows it. The module
/// reads the base once, when it is registered, so the context sets it there.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BasedScreenHostingTests() : WorkflowUiTestContext(("WorkflowUi:BasePath", "ops/wf"))
{
	[Fact]
	public void EveryLinkOfTheScreens_FollowsTheConfiguredBasePath()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [Instance("i-1")] });
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("i-1"));
		ApiClient.ListEntitiesResponse = FakeWorkflowApiClient.Ok(new EntityPageResponse { Entities = [Entity()] });
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(Entity());

		AssertLinks(Render<WorkflowDashboardPage>());
		AssertLinks(Render<WorkflowListPage>());
		AssertLinks(Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1")));
		AssertLinks(Render<EntityListPage>());
		AssertLinks(Render<EntityDetailPage>(parameters => parameters
			.Add(page => page.EntityName, "counter")
			.Add(page => page.EntityKey, "a")));
		AssertLinks(Render<EntityCleanupPage>());
	}

	private static void AssertLinks<TComponent>(IRenderedComponent<TComponent> cut)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
	{
		string?[] links = [.. cut.FindAll("a[href]").Select(static link => link.GetAttribute("href"))];

		Assert.NotEmpty(links);
		Assert.All(links, static link => Assert.StartsWith("ops/wf/", link, StringComparison.Ordinal));
	}

	private static WorkflowInstanceResponse Instance(string instanceId) => new()
	{
		InstanceId = instanceId,
		Name = "Sample",
		Status = "Running",
		CreatedTime = DateTimeOffset.UtcNow,
		LastUpdatedTime = DateTimeOffset.UtcNow,
	};

	private static EntityResponse Entity() => new()
	{
		InstanceId = "@counter@a",
		Name = "counter",
		Key = "a",
		LastModifiedTime = DateTimeOffset.UtcNow,
	};
}
