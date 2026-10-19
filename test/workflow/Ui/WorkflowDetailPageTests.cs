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
public sealed class WorkflowDetailPageTests : WorkflowUiTestContext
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

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_ShowsATerminateButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Contains("Terminate", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACompletedInstance_HasNoTerminateButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.DoesNotContain("Terminate", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingTerminate_ConfirmingTheDialog_CallsTheApiAndShowsConfirmation()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		DialogButton(dialogHost, "Terminate").Click();

		Assert.Contains("terminate:default:i-1", ApiClient.Calls);
		Assert.Contains("Termination requested.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingTerminate_CancelingTheDialog_CallsNothing()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("terminate:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingTerminate_TypingAReason_ForwardsItToTheApi()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		dialogHost.Find("textarea").Input("Draining before a deploy.");
		DialogButton(dialogHost, "Terminate").Click();

		Assert.Equal("Draining before a deploy.", ApiClient.LastControlRequest?.Reason);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingTerminate_LeavingTheReasonBlank_UsesTheDefaultReason()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		DialogButton(dialogHost, "Terminate").Click();

		Assert.Equal("Terminated from the UI.", ApiClient.LastControlRequest?.Reason);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenTerminateFails_ShowsAnError()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));
		ApiClient.ControlResponse = FakeWorkflowApiClient.NotFound<string>();

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		DialogButton(dialogHost, "Terminate").Click();

		Assert.Contains("Could not terminate workflow (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_ShowsASuspendButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.True(HasButton(cut, "Suspend"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ASuspendedInstance_HasNoSuspendButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Suspended"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Suspend"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ASuspendedInstance_ShowsAResumeButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Suspended"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.True(HasButton(cut, "Resume"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_HasNoResumeButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Resume"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AFailedInstance_ShowsARewindButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Failed"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.True(HasButton(cut, "Rewind"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_HasNoRewindButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Rewind"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_ShowsARaiseEventForm()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.True(HasButton(cut, "Raise event"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACompletedInstance_HasNoRaiseEventForm()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Raise event"));
		Assert.DoesNotContain("Event name", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("textarea"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACompletedInstance_ShowsAPurgeButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.True(HasButton(cut, "Purge"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_HasNoPurgeButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Purge"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingSuspend_ConfirmingTheDialog_CallsTheApiAndShowsConfirmation()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Suspend");
		DialogButton(dialogHost, "Suspend").Click();

		Assert.Contains("suspend:default:i-1", ApiClient.Calls);
		Assert.Contains("Suspension requested.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingSuspend_CancelingTheDialog_CallsNothing()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Suspend");
		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("suspend:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenSuspendFails_ShowsAnError()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));
		ApiClient.ControlResponse = FakeWorkflowApiClient.NotFound<string>();

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Suspend");
		DialogButton(dialogHost, "Suspend").Click();

		Assert.Contains("Could not suspend workflow (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingResume_ConfirmingTheDialog_CallsTheApiAndShowsConfirmation()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Suspended"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Resume");
		DialogButton(dialogHost, "Resume").Click();

		Assert.Contains("resume:default:i-1", ApiClient.Calls);
		Assert.Contains("Resume requested.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingResume_CancelingTheDialog_CallsNothing()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Suspended"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Resume");
		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("resume:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingRewind_ConfirmingTheDialog_CallsTheApiAndShowsConfirmation()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Failed"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Rewind");
		DialogButton(dialogHost, "Rewind").Click();

		Assert.Contains("rewind:default:i-1", ApiClient.Calls);
		Assert.Contains("Rewind requested.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingRewind_CancelingTheDialog_CallsNothing()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Failed"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Rewind");
		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("rewind:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingRaiseEventWithJustAName_CallsTheApiAndShowsConfirmation()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		EventNameInput(cut).Input("MyEvent");
		ClickButton(cut, "Raise event");

		Assert.Contains("raise:MyEvent:default:i-1", ApiClient.Calls);
		Assert.Contains("Event 'MyEvent' raised.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingRaiseEventWithAValidJsonPayload_CallsTheApiAndShowsConfirmation()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		EventNameInput(cut).Input("MyEvent");
		cut.Find("textarea").Input("{\"key\":\"value\"}");
		ClickButton(cut, "Raise event");

		Assert.Contains("raise:MyEvent:default:i-1", ApiClient.Calls);
		Assert.Contains("Event 'MyEvent' raised.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RaisingAnEventWithInvalidJson_ShowsAnErrorAndDoesNotCallTheApi()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		EventNameInput(cut).Input("MyEvent");
		cut.Find("textarea").Input("{not valid json");
		ClickButton(cut, "Raise event");

		Assert.Contains("The payload is not valid JSON.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("raise:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingPurge_ConfirmingTheDialog_CallsTheApiAndHidesTheDetail()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));
		ApiClient.PurgeWorkflowResponse = FakeWorkflowApiClient.Ok(new PurgeResponse { DeletedInstanceCount = 1 });

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Purge");
		DialogButton(dialogHost, "Purge").Click();

		Assert.Contains("purge:default:i-1", ApiClient.Calls);
		Assert.Contains("Purged 1 instance(s).", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("button"));
		Assert.DoesNotContain("History", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenPurgeFails_ShowsAnError()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));
		ApiClient.PurgeWorkflowResponse = FakeWorkflowApiClient.NotFound<PurgeResponse>();

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Purge");
		DialogButton(dialogHost, "Purge").Click();

		Assert.Contains("Could not purge workflow (404).", cut.Markup, StringComparison.Ordinal);
		Assert.True(HasButton(cut, "Purge"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingPurge_CancelingTheDialog_CallsNothing()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Purge");

		// Nothing may happen on the click alone.
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("purge:", StringComparison.Ordinal));

		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("purge:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AContinuedAsNewInstance_HasNoPurgeButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "ContinuedAsNew"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Purge"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenTheHistoryCannotBeLoaded_ShowsAnErrorRatherThanAnEmptyHistory()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.NotFound<IReadOnlyList<WorkflowHistoryEventResponse>>();

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Contains("Could not load history (404).", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("No history events found.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AfterAnAcceptedAction_ReloadsTheInstance()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Terminated"));
		DialogButton(dialogHost, "Terminate").Click();

		Assert.Contains("Termination requested.", cut.Markup, StringComparison.Ordinal);
		Assert.False(HasButton(cut, "Terminate"));
		Assert.True(HasButton(cut, "Purge"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenTheReloadAfterAnActionFails_KeepsTheInstanceAndSaysSo()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		ClickButton(cut, "Terminate");
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.NotFound<WorkflowInstanceResponse>();
		DialogButton(dialogHost, "Terminate").Click();

		Assert.Contains("Termination requested.", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Could not refresh workflow (404).", cut.Markup, StringComparison.Ordinal);
		Assert.True(HasButton(cut, "Terminate"));
	}

	[Theory]
	[InlineData("Running", "Suspend")]
	[InlineData("Suspended", "Resume")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenSuspendAndResumeAreNotSupported_HasNoButtonForEither(string status, string buttonText)
	{
		ApiClient.GetEntrypointResponse = Entrypoint(suspendResume: false);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, buttonText));
		Assert.True(HasButton(cut, "Terminate"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenNotAuthorizedForControl_ARunningInstanceShowsNoControlButtons()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));
		DenyPolicy(WorkflowApiPolicyNames.WORKFLOWS_CONTROL);

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Terminate"));
		Assert.False(HasButton(cut, "Suspend"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenNotAuthorizedForRaiseEvent_ARunningInstanceShowsNoRaiseEventForm()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));
		DenyPolicy(WorkflowApiPolicyNames.WORKFLOWS_RAISE_EVENT);

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Raise event"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenNotAuthorizedForPurge_ACompletedInstanceShowsNoPurgeButton()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed"));
		DenyPolicy(WorkflowApiPolicyNames.WORKFLOWS_PURGE);

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.False(HasButton(cut, "Purge"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhileAnActionIsInFlight_APressOnAnotherOrTheSameButtonSendsNothing()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Running"));
		TaskCompletionSource<ApiResponse<string>> held = new();
		ApiClient.ControlPending = held.Task;

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));
		await EventNameInput(cut).InputAsync(new ChangeEventArgs { Value = "MyEvent" });
		ClickButton(cut, "Raise event");

		// A test press reaches the handler of a disabled button, as a second press in flight does in a browser.
		Assert.True(ActionButtons(cut).Single(static button => button.TextContent.Contains("Terminate", StringComparison.Ordinal)).HasAttribute("disabled"));
		ClickButton(cut, "Raise event");
		ClickButton(cut, "Terminate");
		ClickButton(cut, "Suspend");

		Assert.Single(ApiClient.Calls, static call => call.StartsWith("raise:", StringComparison.Ordinal));
		Assert.Empty(dialogHost.FindAll("[data-testid=confirm-ok]"));

		await cut.InvokeAsync(() => held.SetResult(FakeWorkflowApiClient.Ok("accepted")));
		cut.WaitForAssertion(() => Assert.Contains("Event 'MyEvent' raised.", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheBackLink_KeepsTheFiltersOfTheListThatWasShownLast()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/instances?status=Failed&name=Order");
		Render<WorkflowListPage>();

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Equal("workflow/hubs/default/instances?name=Order&status=Failed", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheBackLink_OfAPageThatSawNoList_IsTheWholeList()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Equal("workflow/hubs/default/instances", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheBackLink_DropsTheFiltersOfAnotherHub()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/instances?status=Failed");
		Render<WorkflowListPage>();

		// The list is left before the hub changes; one still shown would be rebuilt for the new hub and remembered for it.
		await DisposeComponentsAsync();
		Services.GetRequiredService<WorkflowHubSelection>().Select("other");

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Equal("workflow/hubs/other/instances", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHeader_ShowsStatusACopyableIdVersionDurationAndTheParent()
	{
		DateTimeOffset created = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed") with
		{
			Version = "2.1",
			CreatedTime = created,
			CompletedTime = created.AddSeconds(125),
			ParentInstanceId = "parent-1",
			ParentExecutionId = "p-e1",
		});

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		IElement header = cut.Find("[data-testid=wf-detail-header]");
		Assert.Contains("Completed", header.TextContent, StringComparison.Ordinal);
		Assert.Contains("i-1", header.TextContent, StringComparison.Ordinal);
		Assert.Equal("Copy instance id", header.QuerySelector("[data-testid=copy-button]")!.GetAttribute("aria-label"));
		Assert.Equal("Version 2.1", cut.Find("[data-testid=wf-detail-version]").TextContent);
		Assert.Equal("Duration 2 min 5 s", cut.Find("[data-testid=wf-detail-duration]").TextContent);
		Assert.Equal("workflow/hubs/default/instances/parent-1?execution=p-e1", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
		Assert.Single(cut.FindAll("h1"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AParentWithoutAPageOfItsOwn_IsLinkedToTheListFilteredByItsId()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { ParentInstanceId = "a/../b", ParentExecutionId = "p-e1" });

		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");

		Assert.Equal("workflow/hubs/default/instances?id=a%2F..%2Fb", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHeader_OfARunningInstanceWithoutVersionOrParent_ShowsWhenItWasCreatedAndNoDuration()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.StartsWith("Created", cut.Find("[data-testid=wf-detail-started]").TextContent, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-duration]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-version]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-parent]"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response a held call completes with is handed to the page, as the fake hands out its own.")]
	public void ADirectVisit_ShowsTheListAndThePage_NamedByItsIdUntilItIsRead()
	{
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> held = new();
		ApiClient.GetWorkflowPending = held.Task;

		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");

		Assert.Equal(["Workflows", "i-1"], Crumbs(cut));

		held.SetResult(FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { ParentInstanceId = "parent-1" }));

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Sample"], Crumbs(cut)));
		// The way up of a page that was not walked to stays in the header.
		Assert.Equal("workflow/hubs/default/instances/parent-1", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
		Assert.Single(cut.FindAll("h1"));
		Assert.Single(cut.FindAll("[data-testid=wf-detail-back]"));
	}

	[Theory]
	[InlineData("default")]
	[InlineData("other")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response a held call completes with is handed to the page, as the fake hands out its own.")]
	public void APageThatWasWalkedTo_ShowsWhatLedToIt_AlsoBeforeItIsReadAndWhenItCannotBe(string hub)
	{
		ArgumentNullException.ThrowIfNull(hub);
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		Services.GetRequiredService<WorkflowHubSelection>().Select(hub);
		Walk(hub, "root", "i-1");
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> held = new();
		ApiClient.GetWorkflowPending = held.Task;

		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");

		Assert.Equal(["Workflows", "root", "i-1"], Crumbs(cut));
		Assert.Equal($"workflow/hubs/{hub}/instances/root", cut.FindAll(".wf-breadcrumb a")[1].GetAttribute("href"));

		held.SetResult(FakeWorkflowApiClient.NotFound<WorkflowInstanceResponse>());

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=wf-alert]")));
		Assert.Equal(["Workflows", "root", "i-1"], Crumbs(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ThePage_TellsTheTrailTheNameItRead()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Order" });
		RenderPageOf("i-1");

		Follow("i-1", "child");

		Assert.Equal("Order", Assert.Single(Trail.Ancestors).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACrumb_LeadsToTheExecutionTheAddressNamedLast()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			SampleInstance("i-1", "e-1"),
			SampleInstance("i-1", "e-0"),
		]);
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		navigation.NavigateTo("?execution=e-0");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");
		int changes = 0;
		Trail.Changed += (_, _) => changes++;

		Assert.Equal("e-0", ExecutionAfterFollowing(cut, "i-1"));

		// Back on the page, the user picks the current execution again, then the earlier one: Back of the browser would lead
		// to what the address says now, and so does the crumb.
		navigation.NavigateTo("./");
		Assert.Null(ExecutionAfterFollowing(cut, "i-1"));
		navigation.NavigateTo("?execution=e-0");
		Assert.Equal("e-0", ExecutionAfterFollowing(cut, "i-1"));

		// The tab and the step are not part of a crumb: the trail hears nothing of them.
		changes = 0;
		navigation.NavigateTo("?execution=e-0&tab=history&step=0");
		Assert.Equal(0, changes);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnExecutionPickedBeforeTheInstanceIsRead_IsKeptToo()
	{
		ApiClient.GetWorkflowPending = new TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>>().Task;
		RenderPageOf("i-1");

		Services.GetRequiredService<NavigationManager>().NavigateTo("?execution=e-0");
		Follow("i-1", "child");

		Assert.Equal("e-0", Assert.Single(Trail.Ancestors).ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GoingToAWorkflowOnTheTrail_EndsTheBreadcrumbAtIt()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-2", "e-2"));
		Walk("default", "root", "i-1", "i-2");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-2");

		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Parent" });
		cut.Render(parameters => parameters.Add(page => page.InstanceId, "i-1"));

		Assert.Equal(["Workflows", "root", "Parent"], Crumbs(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThroughTheRouter_AChildShowsTheWayBack_AndTheCrumbEndsTheTrailThere()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Order" });
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default/instances/i-1");
		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order"], Crumbs(cut)));

		await cut.InvokeAsync(() => Trail.Opened("default", "i-1", [], new TrailEntry("i-2", Name: null, ExecutionId: null))).ConfigureAwait(true);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-2", "e-2") with { Name = "Shipment" });
		await cut.InvokeAsync(() => navigation.NavigateTo("workflow/hubs/default/instances/i-2")).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order", "Shipment"], Crumbs(cut)));

		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Order" });
		string crumb = cut.FindAll(".wf-breadcrumb a")[1].GetAttribute("href")!;
		await cut.InvokeAsync(() => navigation.NavigateTo(crumb)).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order"], Crumbs(cut)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AClickSeenAfterThePageWasShown_ShowsOnIt()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Walk("default", "root");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");
		Assert.Equal(["Workflows", "Sample"], Crumbs(cut));

		await cut.InvokeAsync(() => Trail.Opened("default", "root", [], new TrailEntry("i-1", Name: null, ExecutionId: null))).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "root", "Sample"], Crumbs(cut)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LeavingTheInstancePage_ForgetsTheTrail()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Walk("default", "root", "i-1");
		RenderPageOf("i-1");
		Assert.Single(Trail.Ancestors);

		await DisposeComponentsAsync().ConfigureAwait(true);

		Assert.Empty(Trail.Ancestors);
		Assert.Equal(["Workflows", "Sample"], Crumbs(RenderPageOf("i-1")));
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
