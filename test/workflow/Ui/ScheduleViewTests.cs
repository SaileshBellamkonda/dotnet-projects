// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The schedule list and detail screens. What they offer follows the discovery document: the feature the hub reports and
/// the two schedule policies of the API.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScheduleViewTests : WorkflowUiTestContext
{
	private static readonly string[] _actions = ["pause", "trigger", "backfill-from", "delete"];

	[Fact]
	public void WithoutTheFeature_TheListSaysSoAndAsksNothing()
	{
		OfferFeatures([]);

		IRenderedComponent<ScheduleListPage> cut = Render<ScheduleListPage>();

		Assert.Contains("does not offer schedules", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ScheduleClient.Calls);
	}

	[Fact]
	public void WithoutTheFeature_TheDetailSaysSoAndAsksNothing()
	{
		OfferFeatures([]);

		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		Assert.Contains("does not offer schedules", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ScheduleClient.Calls);
	}

	[Fact]
	public void WithoutTheReadPolicy_TheListIsNotShown()
	{
		OfferFeatures([WorkflowApiFeatureNames.SCHEDULES], WorkflowApiPolicyNames.SCHEDULES_READ);

		Render<ScheduleListPage>();

		Assert.Empty(ScheduleClient.Calls);
	}

	[Theory]
	[InlineData(true, null, true)]
	[InlineData(false, null, false)]
	[InlineData(true, WorkflowApiPolicyNames.SCHEDULES_READ, false)]
	public async Task TheNavigationPermission_NeedsTheFeatureAndTheReadPolicy(bool feature, string? denied, bool expected)
	{
		OfferFeatures(feature ? [WorkflowApiFeatureNames.SCHEDULES] : [], denied is null ? [] : [denied]);
		IUiPermissionProvider permissions = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);

		bool granted = await permissions.IsGrantedAsync(WorkflowUiPermissions.SCHEDULES, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expected, granted);
	}

	[Fact]
	public void NoSchedules_RendersTheEmptyMessage()
	{
		Offer();

		IRenderedComponent<ScheduleListPage> cut = Render<ScheduleListPage>();

		Assert.Contains("No schedules found.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AFailedList_RendersTheError()
	{
		Offer();
		ScheduleClient.ListResponse = FakeWorkflowApiClient.Failed<WorkflowSchedulePageResponse>(HttpStatusCode.ServiceUnavailable);

		IRenderedComponent<ScheduleListPage> cut = Render<ScheduleListPage>();

		Assert.Contains("Could not load schedules (503).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ASchedule_IsListedWithItsStateAndALinkToItsPage()
	{
		Offer();
		ScheduleClient.ListResponse = FakeWorkflowApiClient.Ok(new WorkflowSchedulePageResponse
		{
			Schedules = [FakeWorkflowScheduleApiClient.Sample("nightly"), FakeWorkflowScheduleApiClient.Sample("weekly") with { Paused = true }],
		});

		IRenderedComponent<ScheduleListPage> cut = Render<ScheduleListPage>();

		Assert.Equal(2, cut.FindAll("tbody tr").Count);
		Assert.Equal("workflow/hubs/default/schedules/nightly", cut.Find("tbody a").GetAttribute("href"));
		Assert.Contains("Cron 0 2 * * *", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Paused", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void TheDetail_ShowsNextTimesRunsCountersAndWhoWroteIt()
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly") with
		{
			RecentInstanceIds = ["nightly@1", "nightly@2"],
			MissedCount = 7,
			SkippedCount = 9,
			LastError = "The instance id is taken.",
		});
		ScheduleClient.PreviewResponse = FakeWorkflowApiClient.Ok(new WorkflowSchedulePreviewResponse
		{
			DueTimes = [new DateTime(2026, 12, 26, 2, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 27, 2, 0, 0, DateTimeKind.Utc)],
		});

		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		Assert.Equal(2, cut.FindAll("[data-testid=wf-schedule-next-times] li").Count);
		Assert.Equal(
			["workflow/hubs/default/instances/nightly%401", "workflow/hubs/default/instances/nightly%402"],
			cut.FindAll("[data-testid=wf-schedule-runs] a").Select(static link => link.GetAttribute("href")));
		Assert.Equal("The instance id is taken.", cut.Find("[data-testid=wf-schedule-last-error]").TextContent.Trim());

		foreach (string text in new[] { "Created by", "ada", "Updated by", "grace", "Missed", "7", "Skipped", "9" })
		{
			Assert.Contains(text, cut.Markup, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void AnUnknownSchedule_RendersTheError()
	{
		Offer();

		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		Assert.Contains("Could not load schedule (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutTheManagePolicy_NoActionIsOffered()
	{
		Offer(WorkflowApiPolicyNames.SCHEDULES_MANAGE);
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));

		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		Assert.All(_actions, action => Assert.Empty(cut.FindAll($"[data-testid=wf-schedule-{action}]")));
	}

	[Theory]
	[InlineData(false, "pause")]
	[InlineData(true, "resume")]
	public void PauseOrResume_IsOfferedByTheStateAndCallsTheApi(bool paused, string action)
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly") with { Paused = paused });
		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find($"[data-testid=wf-schedule-{action}]").Click();

		cut.WaitForAssertion(() => Assert.Contains($"{action}:default:nightly", ScheduleClient.Calls));
	}

	[Fact]
	public void Trigger_NamesTheStartedInstance()
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));
		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find("[data-testid=wf-schedule-trigger]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Started nightly@manual.", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void ARefusedAction_ShowsTheReasonOfTheApi()
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));
		ScheduleClient.TriggerResponse = FakeWorkflowApiClient.Failed<WorkflowScheduleStartResponse>(HttpStatusCode.Conflict);
		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find("[data-testid=wf-schedule-trigger]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Could not trigger the schedule (409).", cut.Markup, StringComparison.Ordinal));
	}

	// The API starts one instance per request id, so a press after an unknown outcome must repeat the id, and a press
	// after a known one must not.
	[Theory]
	[InlineData(HttpStatusCode.ServiceUnavailable, true)]
	[InlineData(HttpStatusCode.GatewayTimeout, true)]
	[InlineData(HttpStatusCode.RequestTimeout, true)]
	[InlineData(HttpStatusCode.Conflict, false)]
	[InlineData(HttpStatusCode.OK, false)]
	public void Trigger_RepeatsItsRequestIdOnlyWhileTheOutcomeIsUnknown(HttpStatusCode first, bool repeats)
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));
		if (first != HttpStatusCode.OK)
		{
			ScheduleClient.TriggerResponse = FakeWorkflowApiClient.Failed<WorkflowScheduleStartResponse>(first);
		}

		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find("[data-testid=wf-schedule-trigger]").Click();
		cut.WaitForAssertion(() => Assert.False(cut.Find("[data-testid=wf-schedule-trigger]").HasAttribute("disabled")));
		cut.Find("[data-testid=wf-schedule-trigger]").Click();
		cut.WaitForAssertion(() => Assert.Equal(2, ScheduleClient.TriggerRequestIds.Count));

		// The API takes at most 32 characters.
		Assert.All(ScheduleClient.TriggerRequestIds, static id => Assert.Equal(32, id?.Length));
		Assert.Equal(repeats, ScheduleClient.TriggerRequestIds[0] == ScheduleClient.TriggerRequestIds[1]);
	}

	[Fact]
	public void Backfill_SendsTheRangeInUtc()
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));
		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find("[data-testid=wf-schedule-backfill-from]").Input("2026-06-01T10:00");
		cut.Find("[data-testid=wf-schedule-backfill-to]").Input("2026-06-02T10:00");
		cut.Find("[data-testid=wf-schedule-backfill]").Click();

		cut.WaitForAssertion(() => Assert.NotNull(ScheduleClient.LastBackfill));
		Assert.Equal(DateTimeKind.Utc, ScheduleClient.LastBackfill!.From.Kind);
		Assert.Equal(TimeZoneInfo.ConvertTimeToUtc(new DateTime(2026, 6, 1, 10, 0, 0), TimeZoneInfo.Local), ScheduleClient.LastBackfill.From);
	}

	[Fact]
	public void BackfillWithoutARange_AsksForOne()
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));
		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find("[data-testid=wf-schedule-backfill]").Click();

		Assert.Contains("Enter a start and an end", cut.Markup, StringComparison.Ordinal);
		Assert.Null(ScheduleClient.LastBackfill);
	}

	[Fact]
	public void Delete_AsksFirstAndThenLeavesForTheList()
	{
		Offer();
		ScheduleClient.GetResponse = FakeWorkflowApiClient.Ok(FakeWorkflowScheduleApiClient.Sample("nightly"));
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ScheduleDetailPage> cut = RenderDetail();

		cut.Find("[data-testid=wf-schedule-delete]").Click();
		Assert.DoesNotContain("delete:default:nightly", ScheduleClient.Calls);
		dialogHost.WaitForElement("[data-testid=confirm-ok]").Click();

		cut.WaitForAssertion(() => Assert.Contains("delete:default:nightly", ScheduleClient.Calls));
		cut.WaitForAssertion(() => Assert.EndsWith("workflow/hubs/default/schedules", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal));
	}

	private IRenderedComponent<ScheduleDetailPage> RenderDetail()
		=> Render<ScheduleDetailPage>(static parameters => parameters.Add(page => page.ScheduleId, "nightly"));

	private void Offer(params string[] deniedPolicies) => OfferFeatures([WorkflowApiFeatureNames.SCHEDULES], deniedPolicies);
}
