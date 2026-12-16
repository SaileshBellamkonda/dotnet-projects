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

public sealed partial class WorkflowDetailPageTests
{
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
}
