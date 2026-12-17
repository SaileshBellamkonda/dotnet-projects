// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Renders <see cref="WorkflowDetailPage"/> against a <see cref="FakeWorkflowApiClient"/>, including the branch
/// where an instance has no execution id yet and the history call must not happen at all, and every per-instance
/// control action (Terminate, Suspend, Resume, Rewind, RaiseEvent, Purge).
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed partial class WorkflowDetailPageTests : WorkflowUiTestContext
{
	/// <summary>Reports suspend/resume as supported, which the shared fake's default entrypoint does not.</summary>
	public WorkflowDetailPageTests()
	{
		ApiClient.GetEntrypointResponse = Entrypoint();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AKnownInstance_RendersItsDetailsAndHistory()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowHistoryEventResponse>>(
		[
			new WorkflowHistoryEventResponse { SequenceNumber = 0, EventType = "ExecutionStarted" },
		]);

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Contains("i-1", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("history-page:default:i-1:e-1", ApiClient.Calls);
		Assert.True(ApiClient.LastHistoryPageSummary);
		Assert.Equal(2, cut.FindAll("[data-testid=wf-graph-node]").Count);

		Services.GetRequiredService<NavigationManager>().NavigateTo("?tab=history");

		cut.WaitForAssertion(() => Assert.Contains("ExecutionStarted", cut.Find("[data-testid=wf-history]").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceWithOnlyOneExecution_RendersNoExecutionPicker()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			SampleInstance("i-1", "e-1"),
		]);

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Contains("executions:default:i-1", ApiClient.Calls);
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-execution]"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceWithMultipleExecutions_RendersAPickerAndSwitchingReloadsHistory()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			SampleInstance("i-1", "e-1"),
			SampleInstance("i-1", "e-0"),
		]);
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowHistoryEventResponse>>(
		[
			new WorkflowHistoryEventResponse { SequenceNumber = 0, EventType = "ExecutionStarted" },
		]);

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Contains("executions:default:i-1", ApiClient.Calls);
		Assert.Contains("history-page:default:i-1:e-1", ApiClient.Calls);

		cut.Find("[data-testid=wf-detail-execution]").Click();
		cut.Find("[data-testid=wf-execution-option-e-0]").Click();

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-0", ApiClient.Calls));
		Assert.EndsWith("execution=e-0", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	/// <summary>Finds the field that names the event to raise; the page has others, such as the choice of how it is kept up to date.</summary>
	private static IElement EventNameInput(IRenderedComponent<WorkflowDetailPage> cut)
		=> cut.Find("[data-testid=wf-event-name]");

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnknownInstance_RendersTheErrorAlert()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.NotFound<WorkflowInstanceResponse>();

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "missing"));

		Assert.Contains("Could not load workflow (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceWithNoExecutionIdYet_SkipsTheHistoryCall()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", executionId: null));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Contains("No history events found.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("history", StringComparison.Ordinal));
	}

	/// <summary>Reconfigures <see cref="FakeWorkflowApiClient.GetEntrypointResponse"/> to deny exactly one policy.</summary>
	private void DenyPolicy(string policy) => ApiClient.GetEntrypointResponse = Entrypoint(deniedPolicy: policy);

	/// <summary>Builds a discovery document authorizing every policy but <paramref name="deniedPolicy"/>.</summary>
	private static ApiResponse<EntrypointResponse> Entrypoint(bool suspendResume = true, string? deniedPolicy = null) => FakeWorkflowApiClient.Ok(new EntrypointResponse
	{
		TaskHub = "default",
		Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME] = suspendResume },
		Authorized = WorkflowApiPolicyNames.All.ToDictionary(
			candidate => candidate,
			candidate => !string.Equals(candidate, deniedPolicy, StringComparison.Ordinal),
			StringComparer.Ordinal),
	});

	private WorkflowTrail Trail => Services.GetRequiredService<WorkflowTrail>();

	// The trail as the links to child workflows leave it: the last instance is the one shown.
	private void Walk(string hub, params string[] instanceIds)
	{
		Trail.Arrived(hub, instanceIds[0], executionId: null);

		for (int index = 1; index < instanceIds.Length; index++)
		{
			Trail.Opened(hub, instanceIds[index - 1], [], new TrailEntry(instanceIds[index], Name: null, ExecutionId: null));
			Trail.Arrived(hub, instanceIds[index], executionId: null);
		}
	}

	private void Follow(string from, string child)
	{
		Trail.Opened("default", from, [], new TrailEntry(child, Name: null, ExecutionId: null));
		Trail.Arrived("default", child, executionId: null);
	}

	// What a crumb of the page would name: follows to a child, reads it, and returns to the page.
	private string? ExecutionAfterFollowing(IRenderedComponent<WorkflowDetailPage> cut, string instanceId)
	{
		string? execution = null;
		cut.InvokeAsync(() =>
		{
			Follow(instanceId, "child");
			execution = Trail.Ancestors[^1].ExecutionId;
			Trail.Arrived("default", instanceId, execution);
		}).GetAwaiter().GetResult();

		return execution;
	}

	private IRenderedComponent<WorkflowDetailPage> RenderPageOf(string instanceId)
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, instanceId));

	private static string[] Crumbs<TComponent>(IRenderedComponent<TComponent> cut)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> [.. cut.FindAll(".wf-breadcrumb ol > li:not([aria-hidden=true])").Select(static item => item.TextContent.Trim())];

	private static WorkflowInstanceResponse SampleInstance(string instanceId, string? executionId, string status = "Running") => new()
	{
		InstanceId = instanceId,
		ExecutionId = executionId,
		Name = "Sample",
		Status = status,
		CreatedTime = DateTimeOffset.UtcNow,
		LastUpdatedTime = DateTimeOffset.UtcNow,
	};

	/// <summary>Finds the one action button whose text contains <paramref name="buttonText"/> and clicks it.</summary>
	private static void ClickButton(IRenderedComponent<WorkflowDetailPage> cut, string buttonText)
	{
		IElement button = ActionButtons(cut).Single(b => b.TextContent.Contains(buttonText, StringComparison.Ordinal));
		button.Click();
	}

	/// <summary>Gets whether any action button's text contains <paramref name="buttonText"/>.</summary>
	private static bool HasButton(IRenderedComponent<WorkflowDetailPage> cut, string buttonText)
		=> ActionButtons(cut).Any(b => b.TextContent.Contains(buttonText, StringComparison.Ordinal));

	/// <summary>The buttons outside the run section, whose nodes are buttons too and name states such as "Terminated".</summary>
	private static IEnumerable<IElement> ActionButtons(IRenderedComponent<WorkflowDetailPage> cut)
		=> cut.FindAll("button").Where(button => button.Closest(".wf-run") is null);

	/// <summary>Finds a button inside the rendered <see cref="ConfirmDialog"/> by its text.</summary>
	private static IElement DialogButton(IRenderedComponent<OverlayProvider> dialogHost, string text)
		=> dialogHost.FindAll("button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));
}
