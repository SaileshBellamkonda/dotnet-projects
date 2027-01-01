// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using AngleSharp.Dom;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The dialog that creates and changes a schedule, opened from the list and the detail screen. The refusals are the
/// problem responses the schedule routes answer with: 400 for a definition and 409 for a revision that is out of date.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScheduleEditTests : WorkflowUiTestContext
{
	[Fact]
	public void WithoutTheManagePolicy_NeitherScreenOffersTheDialog()
	{
		Offer(WorkflowApiPolicyNames.SCHEDULES_MANAGE);
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));

		Assert.Empty(Render<ScheduleListPage>().FindAll("[data-testid=wf-schedule-new]"));
		Assert.Empty(Render<ScheduleDetailPage>(static parameters => parameters.Add(page => page.ScheduleId, "nightly")).FindAll("[data-testid=wf-schedule-edit]"));
	}

	[Fact]
	public void ANewSchedule_IsSentAsEntered()
	{
		Offer();
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenNew();

		Fill(dialog, "id", "weekly");
		Fill(dialog, "name", "Report");
		Fill(dialog, "cron", "0 3 * * 1");
		Fill(dialog, "catch-up", "01:00:00");
		Press(dialog, "save");

		dialog.WaitForAssertion(() => Assert.Contains("create:default", ScheduleClient.Calls));
		WorkflowScheduleDefinitionModel sent = ScheduleClient.LastDefinition!;
		Assert.Equal(("weekly", "Report", "0 3 * * 1", "UTC", "Skip"), (sent.Id, sent.WorkflowName, sent.Cron, sent.TimeZoneId, sent.Overlap));
		Assert.Equal(TimeSpan.FromHours(1), sent.CatchUpWindow);
		Assert.Null(sent.Interval);
	}

	[Theory]
	[InlineData("5")]
	[InlineData("soon")]
	public void ACatchUpWindowThatIsNoDuration_IsNotSent(string text)
	{
		Offer();
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenNew();

		Fill(dialog, "catch-up", text);
		Press(dialog, "save");

		Assert.Contains("is not a duration", dialog.Markup, StringComparison.Ordinal);
		Assert.Empty(ScheduleClient.Calls);
	}

	[Fact]
	public void InputThatIsNotJson_IsNotSent()
	{
		Offer();
		ScheduleClient.GetResponse = Loaded(static definition => definition with { Input = "{" });
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenEdit();

		Press(dialog, "save");

		Assert.Contains("The input is not valid JSON.", dialog.Markup, StringComparison.Ordinal);
		Assert.Null(ScheduleClient.LastUpdate);
	}

	[Fact]
	public void AnUnchangedEdit_KeepsEveryValueAndTheRevision()
	{
		Offer();
		WorkflowScheduleDefinitionModel stored = new()
		{
			Id = "nightly",
			WorkflowName = "Report",
			WorkflowVersion = "2",
			Input = "{\"a\":1}",
			// A key with '=' and a padded value cannot be written as a line, so they survive only because the entry is untouched.
			Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["team"] = "ops", ["a=b"] = " padded " },
			IsHidden = true,
			Interval = TimeSpan.FromMinutes(90),
			TimeZoneId = "Europe/London",
			StartAt = new DateTime(2026, 6, 1, 10, 0, 42, DateTimeKind.Utc),
			EndAt = new DateTime(2027, 6, 1, 10, 0, 0, DateTimeKind.Utc),
			Overlap = "BufferOne",
			CatchUpWindow = TimeSpan.FromDays(1),
			Note = "keep",
		};
		ScheduleClient.GetResponse = Loaded(_ => stored);
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenEdit();

		Press(dialog, "save");

		dialog.WaitForAssertion(() => Assert.NotNull(ScheduleClient.LastUpdate));
		Assert.Equal(3, ScheduleClient.LastUpdate!.Revision);
		WorkflowScheduleDefinitionModel sent = ScheduleClient.LastUpdate.Definition;
		Assert.Equivalent(stored, sent, strict: true);
	}

	[Fact]
	public void Preview_ShowsTheNextTimes()
	{
		Offer();
		ScheduleClient.PreviewResponse = FakeWorkflowApiClient.Ok(new WorkflowSchedulePreviewResponse
		{
			DueTimes = [new DateTime(2026, 12, 26, 2, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 27, 2, 0, 0, DateTimeKind.Utc)],
		});
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenNew();

		Press(dialog, "preview");

		dialog.WaitForAssertion(() => Assert.Equal(2, dialog.FindAll("[data-testid=wf-schedule-preview-times] li").Count));

		// Times shown for an earlier definition would mislead.
		Fill(dialog, "cron", "0 4 * * *");
		Assert.Empty(dialog.FindAll("[data-testid=wf-schedule-preview-times]"));
	}

	[Fact]
	public async Task ARefusedDefinition_ShowsTheReasonAndKeepsTheDialog()
	{
		Offer();
		ScheduleClient.WriteResponse = await RefusedAsync(HttpStatusCode.BadRequest, "The cron expression is not valid.").ConfigureAwait(true);
		(IRenderedComponent<OverlayProvider> dialog, Task<OverlayResult> answer) = OpenNew();

		Press(dialog, "save");

		dialog.WaitForAssertion(() => Assert.Contains("The cron expression is not valid.", dialog.Markup, StringComparison.Ordinal));
		Assert.False(answer.IsCompleted);
	}

	[Fact]
	public async Task AStaleRevision_SaysSoAndReadsTheCurrentScheduleOnRequest()
	{
		Offer();
		ScheduleClient.GetResponse = Loaded(static definition => definition);
		ScheduleClient.WriteResponse = await RefusedAsync(HttpStatusCode.Conflict, "The schedule was changed in the meantime; read it again.").ConfigureAwait(true);
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenEdit();
		Press(dialog, "save");
		dialog.WaitForAssertion(() => Assert.Contains("changed in the meantime", dialog.Markup, StringComparison.Ordinal));
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly") with { Revision = 4 });

		Press(dialog, "reload");
		dialog.WaitForAssertion(() => Assert.Empty(dialog.FindAll("[data-testid=wf-schedule-edit-reload]")));
		Press(dialog, "save");

		dialog.WaitForAssertion(() => Assert.Equal(4, ScheduleClient.LastUpdate!.Revision));
	}

	[Fact]
	public void TerminateRunning_SaysThatNoCompensationRuns()
	{
		Offer();
		ScheduleClient.GetResponse = Loaded(static definition => definition with { Overlap = "TerminateRunning" });

		(IRenderedComponent<OverlayProvider> dialog, _) = OpenEdit();

		Assert.Contains("runs no compensation", dialog.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Report", false)]
	[InlineData("Unknown", true)]
	public void AWorkflowNameThatNoWorkerPublishes_IsWarnedAbout(string name, bool warned)
	{
		OfferFeatures([WorkflowApiFeatureNames.SCHEDULES, WorkflowApiFeatureNames.DEFINITION_LIST]);
		ApiClient.ListDefinitionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<DefinitionResponse>>([new DefinitionResponse { Kind = "Workflow", Name = "Report", WorkerCount = 1 }]);
		(IRenderedComponent<OverlayProvider> dialog, _) = OpenNew();

		Fill(dialog, "name", name);

		Assert.Equal(warned, dialog.FindAll("[data-testid=wf-schedule-edit-unknown]").Count == 1);
	}

	[Fact]
	public void TheListButton_OpensTheDialogAndGoesToTheNewSchedule()
	{
		Offer();
		IRenderedComponent<OverlayProvider> dialog = RenderOverlays();
		IRenderedComponent<ScheduleListPage> list = Render<ScheduleListPage>();

		list.Find("[data-testid=wf-schedule-new]").Click();
		dialog.WaitForElement("[data-testid=wf-schedule-edit-save]");
		Press(dialog, "save");

		list.WaitForAssertion(() => Assert.EndsWith("workflow/hubs/default/schedules/nightly", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
	}

	[Fact]
	public void TheDetailButton_SavesTheShownScheduleAndReadsItAgain()
	{
		Offer();
		ScheduleClient.GetResponse = Loaded(static definition => definition);
		IRenderedComponent<OverlayProvider> dialog = RenderOverlays();
		IRenderedComponent<ScheduleDetailPage> detail = Render<ScheduleDetailPage>(static parameters => parameters.Add(page => page.ScheduleId, "nightly"));

		detail.Find("[data-testid=wf-schedule-edit]").Click();
		dialog.WaitForElement("[data-testid=wf-schedule-edit-save]");
		Press(dialog, "save");

		detail.WaitForAssertion(() => Assert.Contains("Saved.", detail.Markup, StringComparison.Ordinal));
		Assert.Contains("update:default:nightly", ScheduleClient.Calls);
		Assert.Equal(2, ScheduleClient.Calls.Count(static call => call == "get:default:nightly"));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ASavedSchedule_KeepsItsFairnessKey_AndShowsItOnlyWhereCallersMaySetIt(bool callerKeys)
	{
		OfferFeatures([WorkflowApiFeatureNames.SCHEDULES, .. callerKeys ? new[] { WorkflowApiFeatureNames.WORKFLOW_FAIRNESS_KEY } : []]);
		ScheduleClient.GetResponse = Loaded(static definition => definition with { FairnessKey = "tenant-a" });

		(IRenderedComponent<OverlayProvider> dialog, _) = OpenEdit();

		Assert.Equal(callerKeys, dialog.FindAll("[data-testid=wf-schedule-edit-fairness-key]").Count == 1);
		Press(dialog, "save");

		dialog.WaitForAssertion(() => Assert.Contains("update:default:nightly", ScheduleClient.Calls));
		Assert.Equal("tenant-a", ScheduleClient.LastDefinition!.FairnessKey);
	}

	private static ApiResponse<WorkflowScheduleResponse> Loaded(Func<WorkflowScheduleDefinitionModel, WorkflowScheduleDefinitionModel> change)
	{
		WorkflowScheduleResponse schedule = FakeWorkflowScheduleApiClient.Sample("nightly");
		return FakeWorkflowApiClient.Ok(schedule with { Definition = change(schedule.Definition) });
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership transfers to the returned response.")]
	private static async Task<ApiResponse<WorkflowScheduleResponse>> RefusedAsync(HttpStatusCode status, string detail)
	{
		HttpRequestMessage request = new();
		HttpResponseMessage response = new(status)
		{
			RequestMessage = request,
			Content = new StringContent($$"""{"status":{{(int)status}},"detail":"{{detail}}"}""", Encoding.UTF8, "application/problem+json"),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Post, response, settings).ConfigureAwait(true);
		return new ApiResponse<WorkflowScheduleResponse>(response, default, settings, error);
	}

	private static void Fill(IRenderedComponent<OverlayProvider> dialog, string field, string value)
		=> dialog.Find($"[data-testid=wf-schedule-edit-{field}]").Input(value);

	private static void Press(IRenderedComponent<OverlayProvider> dialog, string button)
		=> dialog.Find($"[data-testid=wf-schedule-edit-{button}]").Click();

	private (IRenderedComponent<OverlayProvider> Dialog, Task<OverlayResult> Answer) OpenNew()
		=> Open(new OverlayParameters().Add(nameof(ScheduleEditDialog.TaskHub), "default"));

	private (IRenderedComponent<OverlayProvider> Dialog, Task<OverlayResult> Answer) OpenEdit()
		=> Open(new OverlayParameters()
			.Add(nameof(ScheduleEditDialog.TaskHub), "default")
			.Add(nameof(ScheduleEditDialog.Schedule), ScheduleClient.GetResponse.Content!));

	private (IRenderedComponent<OverlayProvider> Dialog, Task<OverlayResult> Answer) Open(OverlayParameters parameters)
	{
		IRenderedComponent<OverlayProvider> dialog = RenderOverlays();
		IOverlayService overlays = Services.GetRequiredService<IOverlayService>();
		Task<OverlayResult> answer = null!;
		// A block, so that the call returns once the dialog is open and not once it is answered.
		dialog.InvokeAsync(() => { answer = overlays.ShowDialogAsync<ScheduleEditDialog>("Schedule", parameters); });
		dialog.WaitForElement("[data-testid=wf-schedule-edit-save]");
		return (dialog, answer);
	}

	private void Offer(params string[] deniedPolicies) => OfferFeatures([WorkflowApiFeatureNames.SCHEDULES], deniedPolicies);
}
