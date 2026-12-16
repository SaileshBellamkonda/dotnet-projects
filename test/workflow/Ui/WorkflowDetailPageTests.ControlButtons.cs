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
}
