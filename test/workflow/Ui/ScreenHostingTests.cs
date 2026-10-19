// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// What every screen does as part of a module: it offers to try again when the permissions cannot be read, and it starts
/// over when another task hub is selected.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScreenHostingTests : WorkflowUiTestContext
{
	private const string CHECK_FAILED = "Could not check your permissions (503).";

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public void AScreenOfAHubThatRefusesTheUser_ShowsTheHubNotAvailableView_AndSendsNoPageRequest(HttpStatusCode status)
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);

		IRenderedComponent<StartWorkflowPage> start = Render<StartWorkflowPage>();
		IRenderedComponent<EntityCleanupPage> cleanup = Render<EntityCleanupPage>();
		IRenderedComponent<WorkflowDetailPage> instance = Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

		Assert.Equal("Task hub not available", Assert.Single(start.FindAll("h1")).TextContent.Trim());
		Assert.Equal("Task hub not available", Assert.Single(cleanup.FindAll("h1")).TextContent.Trim());
		Assert.Equal("Task hub not available", Assert.Single(instance.FindAll("h1")).TextContent.Trim());

		Assert.DoesNotContain(ApiClient.Calls, static call => !call.StartsWith("entrypoint:", StringComparison.Ordinal) && call != "hubs");
	}

	[Fact]
	public void TheStartScreen_WhenThePermissionsCannotBeRead_OffersToTryAgain()
	{
		FailDiscovery();
		IRenderedComponent<StartWorkflowPage> cut = Render<StartWorkflowPage>();
		Assert.Contains(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("input"));

		RestoreDiscovery();
		TryAgain(cut);

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input")));
		Assert.DoesNotContain(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheCleanupScreen_WhenThePermissionsCannotBeRead_OffersToTryAgain()
	{
		FailDiscovery();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		Assert.Contains(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);

		RestoreDiscovery();
		TryAgain(cut);

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[role=checkbox]")));
	}

	[Fact]
	public void TheInstanceScreen_WhenThePermissionsCannotBeRead_ShowsTheInstanceAndOffersToTryAgain()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("i-1"));
		FailDiscovery();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));
		Assert.Contains(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
		Assert.Equal("Sample", cut.Find("h1").TextContent.Trim());
		Assert.DoesNotContain(cut.FindAll("button"), static button => button.TextContent.Contains("Terminate", StringComparison.Ordinal));

		RestoreDiscovery();
		TryAgain(cut);

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), static button => button.TextContent.Contains("Terminate", StringComparison.Ordinal)));
		Assert.DoesNotContain(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheEntityScreen_WhenThePermissionsCannotBeRead_ShowsTheEntityAndOffersToTryAgain()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(Entity() with { LockedBy = "@caller@1" });
		FailDiscovery();
		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(page => page.EntityName, "counter")
			.Add(page => page.EntityKey, "a"));
		Assert.Contains(CHECK_FAILED, cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(cut.FindAll("button"), static button => button.TextContent.Contains("Force release", StringComparison.Ordinal));

		RestoreDiscovery();
		TryAgain(cut);

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("button"), static button => button.TextContent.Contains("Force release", StringComparison.Ordinal)));
	}

	[Fact]
	public async Task SelectingAnotherHub_BuildsTheScreenAnewForThatHub()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		Assert.Contains("list:default", ApiClient.Calls);

		await cut.InvokeAsync(() => Services.GetRequiredService<WorkflowHubSelection>().Select("other")).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("list:other", ApiClient.Calls));
	}

	private static void TryAgain<TComponent>(IRenderedComponent<TComponent> cut)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
	{
		IElement retry = cut.FindAll("button").Single(static button => button.TextContent.Contains("Try again", StringComparison.Ordinal));
		retry.Click();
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

	private void FailDiscovery() => ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);

	private void RestoreDiscovery() => ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
	{
		TaskHub = "default",
		Features = new Dictionary<string, bool>(StringComparer.Ordinal),
		Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
	});
}
