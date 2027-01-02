// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers how the address of a screen of a hub is read, and the page of another hub that a switch leads to.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubAddressTests
{
	[Theory]
	[InlineData("workflow", "workflow/hubs/orders", "orders", "")]
	[InlineData("workflow", "workflow/hubs/orders/", "orders", "")]
	[InlineData("workflow", "workflow/hubs/orders/instances/i-1", "orders", "instances/i-1")]
	[InlineData("workflow", "/workflow/hubs/orders/instances?status=Running#top", "orders", "instances")]
	[InlineData("", "hubs/orders/runs", "orders", "runs")]
	[InlineData("/", "hubs/orders/runs", "orders", "runs")]
	[InlineData("ops/wf", "ops/wf/hubs/orders/entities/counter/a", "orders", "entities/counter/a")]
	[InlineData("/ops/wf/", "OPS/WF/Hubs/orders/start", "orders", "start")]
	[InlineData("workflow", "workflow/hubs/my%20hub%231/instances/a%2Fb", "my hub#1", "instances/a%2Fb")]
	[InlineData("workflow", "workflow/hubs/admin/instances", "admin", "instances")]
	public void AHubbedAddress_GivesItsHubAndItsTail(string basePath, string address, string hub, string tail)
	{
		Assert.True(WorkflowHubAddress.TryParse(basePath, address, out WorkflowHubAddress parsed));

		Assert.Equal(hub, parsed.Hub);
		Assert.Equal(tail, parsed.Tail);
	}

	[Theory]
	[InlineData("workflow", "workflow")]
	[InlineData("workflow", "workflow/hubs")]
	[InlineData("workflow", "workflow/hubs/")]
	[InlineData("workflow", "workflow/admin/keys")]
	[InlineData("workflow", "workflow/admin/hubs")]
	[InlineData("workflow", "hubs/orders/instances")]
	[InlineData("workflow", "workflow-x/hubs/orders")]
	[InlineData("workflow", "other/workflow/hubs/orders")]
	[InlineData("", "workflow/hubs/orders")]
	[InlineData("", "admin/keys")]
	[InlineData("", "")]
	[InlineData("workflow", "workflow/hubs/..")]
	[InlineData("workflow", "workflow/hubs/%2e%2e/instances")]
	[InlineData("workflow", "workflow/hubs/a%2Fb/instances")]
	public void AnythingElse_IsNotAHubbedAddress(string basePath, string address)
	{
		Assert.False(WorkflowHubAddress.TryParse(basePath, address, out _));
	}

	[Theory]
	[InlineData("", "dashboard")]
	[InlineData("instances", "instances")]
	[InlineData("instances/i-1", "instances")]
	[InlineData("instances/a%2Fb/c", "instances")]
	[InlineData("runs", "runs")]
	[InlineData("start", "start")]
	[InlineData("workers", "workers")]
	[InlineData("limits", "limits")]
	[InlineData("entities", "entities")]
	[InlineData("entities/counter/a", "entities")]
	[InlineData("entities/counter/a/b", "entities")]
	[InlineData("entities/cleanup", "cleanup")]
	[InlineData("entities/cleanup/x", "entities")]
	[InlineData("approvals", "approvals")]
	[InlineData("approvals/a-1", "approvals")]
	[InlineData("schedules", "schedules")]
	[InlineData("schedules/s-1", "schedules")]
	[InlineData("Schedules/a%2Fb", "schedules")]
	[InlineData("INSTANCES/i-1", "instances")]
	[InlineData("nonsense/here", "dashboard")]
	// A name that only resembles a screen is not one.
	[InlineData("run", "dashboard")]
	[InlineData("starts", "dashboard")]
	[InlineData("worker", "dashboard")]
	[InlineData("instanced", "dashboard")]
	[InlineData("schedule", "dashboard")]
	[InlineData("schedulez", "dashboard")]
	[InlineData("entitled", "dashboard")]
	[InlineData("approval", "dashboard")]
	public void ASwitch_LeadsToTheMatchingPageOfTheOtherHub(string tail, string page)
	{
		WorkflowHubUrls other = new WorkflowUiUrls("ops/wf").ForHub("my hub#1");
		string root = "ops/wf/hubs/my%20hub%231";
		string expected = page switch
		{
			"dashboard" => root,
			"cleanup" => root + "/entities/cleanup",
			_ => $"{root}/{page}",
		};

		Assert.Equal(expected, new WorkflowHubAddress("default", tail).In(other));
	}

	[Fact]
	public void ASwitch_DropsTheQuery_AndLeadsToTheSameFixedPlaceUnderTheEmptyBase()
	{
		Assert.True(WorkflowHubAddress.TryParse(string.Empty, "hubs/default/instances/i-1?x=1", out WorkflowHubAddress parsed));

		Assert.Equal("hubs/other/instances", parsed.In(new WorkflowUiUrls(string.Empty).ForHub("other")));
	}
}
