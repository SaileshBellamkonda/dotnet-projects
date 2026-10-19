// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// A detail page stays when its address moves to another instance or entity. What was asked for the one before and
/// answers afterwards must not be shown, reported or acted on under the new address.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The responses a held call completes with are handed to the page, as the fake hands out its own.")]
[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "A click returns while its handler waits for a held call; the awaited form would wait for the handler.")]
public sealed class DetailPageStaleAnswerTests : WorkflowUiTestContext
{
	[Fact]
	public async Task AnInstanceThatAnswersAfterTheMove_IsDropped()
	{
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> first = new();
		ApiClient.GetWorkflowPending = first.Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("i-1");

		ApiClient.GetWorkflowPending = null;
		ApiClient.GetWorkflowResponse = Instance("i-2", "e-2");
		MoveTo(cut, "i-2");
		await CompleteAsync(cut.FindComponent<InstanceDetailView>(), first, Instance("i-1", "e-1")).ConfigureAwait(true);

		Assert.Equal("i-2", ShownInstanceId(cut));
		ActionButton(cut, "Terminate").Click();
		dialogHost.FindAll("button").Single(button => button.TextContent.Contains("Terminate", StringComparison.Ordinal)).Click();
		Assert.Contains("terminate:default:i-2", ApiClient.Calls);
		Assert.Equal("i-2", ShownInstanceId(cut));
	}

	[Fact]
	public async Task ANameThatAnswersAfterTheMove_NamesNoCrumb()
	{
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> first = new();
		ApiClient.GetWorkflowPending = first.Task;
		WorkflowTrail trail = Services.GetRequiredService<WorkflowTrail>();
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("i-1");

		ApiClient.GetWorkflowPending = null;
		ApiClient.GetWorkflowResponse = Instance("i-2", "e-2");
		await cut.InvokeAsync(() => trail.Opened("default", "i-1", [], new TrailEntry("i-2", Name: null, ExecutionId: null))).ConfigureAwait(true);
		MoveTo(cut, "i-2");
		// A name of its own, so that it would show on whichever crumb took it.
		ApiResponse<WorkflowInstanceResponse> late = FakeWorkflowApiClient.Ok(Instance("i-1", "e-1").Content! with { Name = "Late" });
		await CompleteAsync(cut.FindComponent<InstanceDetailView>(), first, late).ConfigureAwait(true);

		await cut.InvokeAsync(() =>
		{
			trail.Opened("default", "i-2", [], new TrailEntry("i-3", Name: null, ExecutionId: null));
			trail.Arrived("default", "i-3", executionId: null);
		}).ConfigureAwait(true);

		// Nothing was read for the first instance; the second one has its own name.
		Assert.Equal([null, "Sample"], trail.Ancestors.Select(static entry => entry.Name));
	}

	[Fact]
	public async Task ExecutionsThatAnswerAfterTheMove_AreDropped()
	{
		TaskCompletionSource<ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>> first = new();
		ApiClient.GetWorkflowResponse = Instance("i-1", "e-1");
		ApiClient.ListWorkflowExecutionsPending = first.Task;
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("i-1");

		ApiClient.ListWorkflowExecutionsPending = null;
		ApiClient.GetWorkflowResponse = Instance("i-2", "e-2");
		MoveTo(cut, "i-2");
		await CompleteAsync(cut.FindComponent<InstanceDetailView>(), first, FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			Instance("i-1", "e-1").Content!,
			Instance("i-1", "e-0").Content!,
		])).ConfigureAwait(true);

		Assert.Empty(cut.FindAll("[data-testid=wf-detail-execution]"));
		Assert.DoesNotContain("history-page:default:i-2:e-1", ApiClient.Calls);
		Assert.Equal("i-2", ShownInstanceId(cut));
	}

	[Fact]
	public void TheRaiseEventFields_AreEmptyForAnotherInstance()
	{
		ApiClient.GetWorkflowResponse = Instance("i-1", "e-1");
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("i-1");
		cut.Find("[data-testid=wf-event-name]").Input("approve");
		cut.Find("[data-testid=wf-event-payload]").Input("{\"ok\":true}");

		ApiClient.GetWorkflowResponse = Instance("i-2", "e-2");
		MoveTo(cut, "i-2");

		Assert.Equal(string.Empty, cut.Find("[data-testid=wf-event-name]").GetAttribute("value") ?? string.Empty);
		Assert.True(ActionButton(cut, "Raise event").HasAttribute("disabled"));
		cut.Find("[data-testid=wf-event-name]").Input("other");
		ActionButton(cut, "Raise event").Click();
		Assert.Contains("raise:other:default:i-2", ApiClient.Calls);
	}

	[Fact]
	public async Task AnActionStillInFlight_LeavesTheOtherInstanceAlone()
	{
		TaskCompletionSource<ApiResponse<string>> raise = new();
		ApiClient.GetWorkflowResponse = Instance("i-1", "e-1");
		ApiClient.ControlPending = raise.Task;
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("i-1");
		cut.Find("[data-testid=wf-event-name]").Input("approve");
		ActionButton(cut, "Raise event").Click();

		ApiClient.GetWorkflowResponse = Instance("i-2", "e-2");
		MoveTo(cut, "i-2");

		Assert.False(ActionButton(cut, "Terminate").HasAttribute("disabled"));

		await CompleteAsync(cut.FindComponent<InstanceDetailView>(), raise, FakeWorkflowApiClient.Ok("accepted")).ConfigureAwait(true);

		Assert.DoesNotContain("Event 'approve' raised.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task APurgeThatAnswersAfterTheMove_DoesNotMarkTheOtherInstancePurged()
	{
		TaskCompletionSource<ApiResponse<PurgeResponse>> purge = new();
		ApiClient.GetWorkflowResponse = Instance("i-1", "e-1", "Completed");
		ApiClient.PurgeWorkflowPending = purge.Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderInstance("i-1");
		ActionButton(cut, "Purge").Click();
		dialogHost.FindAll("button").Single(button => button.TextContent.Contains("Purge", StringComparison.Ordinal)).Click();

		ApiClient.GetWorkflowResponse = Instance("i-2", "e-2");
		MoveTo(cut, "i-2");
		await CompleteAsync(cut.FindComponent<InstanceDetailView>(), purge, FakeWorkflowApiClient.Ok(new PurgeResponse { DeletedInstanceCount = 1 })).ConfigureAwait(true);

		Assert.DoesNotContain("Purged 1 instance(s).", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("i-2", ShownInstanceId(cut));
	}

	[Fact]
	public async Task AnEntityThatAnswersAfterTheMove_IsDropped()
	{
		TaskCompletionSource<ApiResponse<EntityResponse>> first = new();
		ApiClient.GetEntityPending = first.Task;
		IRenderedComponent<EntityDetailPage> cut = RenderEntity("a");

		ApiClient.GetEntityPending = null;
		ApiClient.GetEntityResponse = Entity("b");
		MoveToEntity(cut, "b");
		await CompleteAsync(cut.FindComponent<EntityDetailView>(), first, Entity("a")).ConfigureAwait(true);

		Assert.Equal("@counter@b", cut.Find("h1").TextContent.Trim());
	}

	[Fact]
	public async Task PendingOperationsThatAnswerAfterTheMove_AreDropped()
	{
		TaskCompletionSource<ApiResponse<IReadOnlyList<EntityBacklogMessageResponse>>> backlog = new();
		ApiClient.GetEntityResponse = Entity("a");
		ApiClient.GetEntityBacklogPending = backlog.Task;
		IRenderedComponent<EntityDetailPage> cut = RenderEntity("a");
		ActionButtonOf(cut, "View pending operations").Click();

		ApiClient.GetEntityResponse = Entity("b");
		MoveToEntity(cut, "b");

		Assert.False(ActionButtonOf(cut, "View pending operations").HasAttribute("disabled"));

		await CompleteAsync(cut.FindComponent<EntityDetailView>(), backlog, FakeWorkflowApiClient.Ok<IReadOnlyList<EntityBacklogMessageResponse>>(
		[
			new EntityBacklogMessageResponse { MessageId = "m1", EventType = "OperationOfA", AvailableAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow },
		])).ConfigureAwait(true);

		Assert.DoesNotContain("OperationOfA", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AForceReleaseThatAnswersAfterTheMove_ReportsNothingOnTheOtherEntity()
	{
		TaskCompletionSource<ApiResponse<string>> release = new();
		ApiClient.GetEntityResponse = Entity("a");
		ApiClient.ControlPending = release.Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityDetailPage> cut = RenderEntity("a");
		ActionButtonOf(cut, "Force release lock").Click();
		dialogHost.FindAll("button").Single(button => button.TextContent.Contains("Force release", StringComparison.Ordinal)).Click();

		ApiClient.GetEntityResponse = Entity("b");
		MoveToEntity(cut, "b");

		Assert.False(ActionButtonOf(cut, "Force release lock").HasAttribute("disabled"));

		await CompleteAsync(cut.FindComponent<EntityDetailView>(), release, FakeWorkflowApiClient.Ok("accepted")).ConfigureAwait(true);

		Assert.DoesNotContain("requested.", cut.Markup, StringComparison.Ordinal);
	}

	private static ApiResponse<WorkflowInstanceResponse> Instance(string instanceId, string executionId, string status = "Running")
		=> FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = instanceId,
			ExecutionId = executionId,
			Name = "Sample",
			Status = status,
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});

	private static ApiResponse<EntityResponse> Entity(string key)
		=> FakeWorkflowApiClient.Ok(new EntityResponse
		{
			InstanceId = $"@counter@{key}",
			Name = "counter",
			Key = key,
			LastModifiedTime = DateTimeOffset.UtcNow,
			LockedBy = "@caller@1",
			BacklogQueueSize = 1,
		});

	private IRenderedComponent<WorkflowDetailPage> RenderInstance(string instanceId)
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, instanceId));

	private static void MoveTo(IRenderedComponent<WorkflowDetailPage> cut, string instanceId)
		=> cut.Render(parameters => parameters.Add(page => page.InstanceId, instanceId));

	private IRenderedComponent<EntityDetailPage> RenderEntity(string key)
		=> Render<EntityDetailPage>(parameters => parameters.Add(page => page.EntityName, "counter").Add(page => page.EntityKey, key));

	private static void MoveToEntity(IRenderedComponent<EntityDetailPage> cut, string key)
		=> cut.Render(parameters => parameters.Add(page => page.EntityName, "counter").Add(page => page.EntityKey, key));

	// Completes a held call and waits for the render that ends what waited for it: a lifecycle method and an event handler
	// each render once more when they finish, whether they took the answer or dropped it.
	private static async Task CompleteAsync<TView, T>(IRenderedComponent<TView> view, TaskCompletionSource<T> held, T answer)
		where TView : class, Microsoft.AspNetCore.Components.IComponent
	{
		int renders = view.RenderCount;
		held.SetResult(answer);
		await view.WaitForStateAsync(() => view.RenderCount > renders).ConfigureAwait(true);
	}

	private static string ShownInstanceId(IRenderedComponent<WorkflowDetailPage> cut)
		=> cut.Find("[data-testid=wf-detail-header] .wf-detail-id .ui-mono").TextContent.Trim();

	private static IElement ActionButton(IRenderedComponent<WorkflowDetailPage> cut, string text)
		=> cut.FindAll("[data-testid=wf-detail-actions] button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));

	private static IElement ActionButtonOf(IRenderedComponent<EntityDetailPage> cut, string text)
		=> cut.FindAll("button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));
}
