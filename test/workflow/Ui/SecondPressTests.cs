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
/// Covers a second press of an action that asks first, before the page has drawn its button disabled, and while the
/// action is on its way: no second question is asked and nothing is sent twice. A button of Lumeo that is disabled still
/// runs its handler here, as it does for a press the browser sent before it knew.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecondPressTests : WorkflowUiTestContext
{
	[Theory]
	[InlineData("Terminate selected", "Terminate", "terminate-many:", "Running")]
	[InlineData("Purge selected", "Purge", "purge-many", "Completed")]
	public void ABulkAction_IsAskedAndSentOnce(string action, string confirm, string call, string status)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_BULK_CONTROL, WorkflowApiFeatureNames.WORKFLOW_PURGE]);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances =
			[
				new WorkflowInstanceResponse
				{
					InstanceId = "one",
					Name = "Order",
					Status = status,
					CreatedTime = DateTimeOffset.UtcNow,
					LastUpdatedTime = DateTimeOffset.UtcNow,
				},
			],
		});
		ApiClient.BulkControlPending = new TaskCompletionSource<ApiResponse<BulkControlResponse>>().Task;
		ApiClient.PurgeWorkflowsPending = new TaskCompletionSource<ApiResponse<PurgeResponse>>().Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowListPage> cut = Render<WorkflowListPage>();
		cut.Find("[data-testid=record-select-all]").Click();

		AssertAskedAndSentOnce(dialogHost, () => Button(cut, action).Click(), confirm, () => ApiClient.Calls, call);
	}

	[Theory]
	[InlineData("Initialize default", "Initialize", null, "create-hub:")]
	[InlineData("Delete default", "Delete hub", "default", "delete-hub:")]
	public void AHubAction_IsAskedAndSentOnce(string action, string confirm, string? typed, string call)
	{
		OfferFeatures([WorkflowApiFeatureNames.ADMIN]);
		AdminClient.CommandPending = new TaskCompletionSource<ApiResponse<string>>().Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminHubsPage> cut = Render<AdminHubsPage>();

		AssertAskedAndSentOnce(dialogHost, () => cut.Find($"button[aria-label='{action}']").Click(), confirm, () => AdminClient.Calls, call, typed);
	}

	[Fact]
	public void ARevocation_IsAskedAndSentOnce()
	{
		OfferFeatures([WorkflowApiFeatureNames.ADMIN, WorkflowApiFeatureNames.ADMIN_API_KEYS]);
		AdminClient.ListApiKeysResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowApiKeyResponse>>(
		[
			new WorkflowApiKeyResponse
			{
				Id = Guid.NewGuid(),
				HubName = "default",
				Name = "old-worker",
				KeyPrefix = "gbk_old",
				Scopes = "workflow.store",
				IsActive = true,
				CreatedAt = DateTimeOffset.UtcNow,
				UpdatedAt = DateTimeOffset.UtcNow,
			},
		]);
		AdminClient.CommandPending = new TaskCompletionSource<ApiResponse<string>>().Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminKeysPage> cut = Render<AdminKeysPage>();

		AssertAskedAndSentOnce(dialogHost, () => cut.Find("button[aria-label='Revoke old-worker']").Click(), "Revoke key", () => AdminClient.Calls, "revoke-key:", "old-worker");
	}

	[Fact]
	public void AForceRelease_IsAskedAndSentOnce()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(new EntityResponse
		{
			InstanceId = "@counter@a",
			Name = "counter",
			Key = "a",
			LastModifiedTime = DateTimeOffset.UtcNow,
			LockedBy = "@caller@1",
		});
		ApiClient.ControlPending = new TaskCompletionSource<ApiResponse<string>>().Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(page => page.EntityName, "counter")
			.Add(page => page.EntityKey, "a"));

		AssertAskedAndSentOnce(dialogHost, () => Button(cut, "Force release lock").Click(), "Force release", () => ApiClient.Calls, "forceReleaseLock:");
	}

	[Fact]
	public void ACleanup_IsAskedAndSentOnce_AndNoScanStartsWhileItApplies()
	{
		OfferFeatures([WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID]);
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b"],
		});
		ApiClient.ApplyEntityCleanupPending = new TaskCompletionSource<ApiResponse<EntityCleanupApplyResponse>>().Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		cut.FindAll("[role=checkbox]")[0].Click();
		Button(cut, "Scan").Click();

		AssertAskedAndSentOnce(dialogHost, () => Button(cut, "Apply cleanup").Click(), "Delete", () => ApiClient.Calls, "cleanup-apply:");

		// The page marks the cleanup as applying after the dialog closes, so the disabled state is waited for.
		cut.WaitForAssertion(() => Assert.True(Button(cut, "Scan").HasAttribute("disabled")));
		Button(cut, "Scan").Click();
		Assert.Single(ApiClient.Calls, static call => call.StartsWith("cleanup:", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Terminate", "Running", "Terminate", "terminate:")]
	[InlineData("Suspend", "Running", "Suspend", "suspend:")]
	[InlineData("Resume", "Suspended", "Resume", "resume:")]
	[InlineData("Rewind", "Failed", "Rewind", "rewind:")]
	[InlineData("Purge", "Completed", "Purge", "purge:")]
	[InlineData("Restart", "Failed", "Restart", "restart:")]
	public void AnInstanceAction_IsAskedAndSentOnce(string action, string status, string confirm, string call)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME, WorkflowApiFeatureNames.WORKFLOW_RESTART]);
		ApiClient.ControlPending = new TaskCompletionSource<ApiResponse<string>>().Task;
		ApiClient.PurgeWorkflowPending = new TaskCompletionSource<ApiResponse<PurgeResponse>>().Task;
		ApiClient.RestartWorkflowPending = new TaskCompletionSource<ApiResponse<StartWorkflowResponse>>().Task;
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance(status, out IRenderedComponent<OverlayProvider> dialogHost);

		AssertAskedAndSentOnce(dialogHost, () => InstanceButton(cut, action).Click(), confirm, () => ApiClient.Calls, call);
	}

	[Fact]
	public void AnotherInstanceAction_IsNotAskedWhileOneIsAsked()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME]);
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("Running", out IRenderedComponent<OverlayProvider> dialogHost);

		InstanceButton(cut, "Terminate").Click();
		InstanceButton(cut, "Suspend").Click();

		Assert.Single(dialogHost.FindAll("[role=alertdialog], [role=dialog]"));
	}

	[Fact]
	public void ARerun_IsAskedAndSentOnce()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_RERUN]);
		ApiClient.ControlPending = new TaskCompletionSource<ApiResponse<string>>().Task;
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.Sequential));
		foreach (WorkflowHistoryEventResponse row in RunGraphFixtures.Sequential)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}

		Services.GetRequiredService<NavigationManager>().NavigateTo("?step=2");
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("Completed", out IRenderedComponent<OverlayProvider> dialogHost);

		AssertAskedAndSentOnce(
			dialogHost,
			() => cut.Find("[data-testid=wf-step-rerun]").Click(),
			"Re-run",
			() => ApiClient.Calls,
			"rerun:");
	}

	[Fact]
	public void AMaintenanceRound_IsAskedAndRunOnce()
	{
		OfferFeatures([WorkflowApiFeatureNames.ADMIN, WorkflowApiFeatureNames.ADMIN_MAINTENANCE]);
		AdminClient.CommandPending = new TaskCompletionSource<ApiResponse<string>>().Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminMaintenancePage> cut = Render<AdminMaintenancePage>();

		AssertAskedAndSentOnce(dialogHost, () => Button(cut, "Run maintenance").Click(), "Run now", () => AdminClient.Calls, "maintenance:", "default");
	}

	private IRenderedComponent<WorkflowDetailPage> RenderInstance(string status, out IRenderedComponent<OverlayProvider> dialogHost)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			ExecutionId = "e-1",
			Name = "Order",
			Status = status,
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		dialogHost = RenderOverlays();
		return Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));
	}

	private static IElement InstanceButton(IRenderedComponent<WorkflowDetailPage> cut, string text)
		=> cut.FindAll("[data-testid=wf-detail-actions] button").Single(button => button.TextContent.Trim() == text);

	// The question is pressed for twice and confirmed, then asked for again while the answer to the action is awaited.
	private static void AssertAskedAndSentOnce(
		IRenderedComponent<OverlayProvider> dialogHost,
		Action press,
		string confirm,
		Func<List<string>> calls,
		string call,
		string? typed = null)
	{
		press();
		press();

		Assert.Single(dialogHost.FindAll("button"), button => button.TextContent.Trim() == confirm);

		if (typed is not null)
		{
			dialogHost.Find("input").Input(typed);
		}

		dialogHost.FindAll("button").Single(button => button.TextContent.Trim() == confirm).Click();
		dialogHost.WaitForAssertion(() => Assert.DoesNotContain(dialogHost.FindAll("button"), button => button.TextContent.Trim() == confirm));
		press();

		Assert.DoesNotContain(dialogHost.FindAll("button"), button => button.TextContent.Trim() == confirm);
		Assert.Single(calls(), made => made.StartsWith(call, StringComparison.Ordinal));
	}

	private static IElement Button<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.FindAll("button").Single(button => button.TextContent.Trim() == text);
}
