// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>Covers the inbox: what it lists, the decisions it sends and what it says when it cannot.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalInboxViewTests : ApprovalsUiTestContext
{
	[Fact]
	public void PendingApprovals_AreListedWithGroupDescriptionAndExpiry()
	{
		WorkflowApprovalResponse approval = FakeWorkflowApprovalApiClient.Approval();
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(approval);

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains("finance", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Pay invoice 42?", cut.Markup, StringComparison.Ordinal);
		Assert.NotEmpty(cut.FindAll($"time[datetime='{approval.ExpiresAt.ToString("O", CultureInfo.InvariantCulture)}']"));
		Assert.Equal(["Pending"], ApprovalClient.LastStatuses);
		Assert.Null(ApprovalClient.LastGroupNames);
		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/approvals/a-1");
		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/instances/order-42");
	}

	[Fact]
	public void ADescription_IsShownAsTextNeverAsMarkup()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(
			FakeWorkflowApprovalApiClient.Approval() with { Description = "<b>Pay</b>" });

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Equal("<b>Pay</b>", cut.Find(".wf-approval-description").TextContent);
		Assert.Empty(cut.FindAll(".wf-approval-description b"));
	}

	[Fact]
	public void Approving_SendsTheDecisionOnceConfirmedAndReadsAnew()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Button(cut, "Approve").Click();
		Assert.DoesNotContain("decide:default:a-1", ApprovalClient.Calls);
		Button(dialogHost, "Approve").Click();

		cut.WaitForAssertion(() => Assert.Contains("Approval recorded.", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("decide:default:a-1", ApprovalClient.Calls);
		Assert.Equal("Approve", ApprovalClient.LastDecision!.Decision);
		Assert.Null(ApprovalClient.LastDecision.Reason);
		Assert.Equal(2, ApprovalClient.Calls.Count(call => call == "list:default"));
	}

	[Fact]
	public void DenyingWithoutAReason_MakesNoCall()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Button(cut, "Deny").Click();
		Assert.True(Button(dialogHost, "Deny").HasAttribute("disabled"));
		dialogHost.Find("textarea").Input("   ");
		Button(dialogHost, "Deny").Click();

		Assert.DoesNotContain("decide:default:a-1", ApprovalClient.Calls);
	}

	[Fact]
	public void DenyingWithAReason_SendsBoth()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Button(cut, "Deny").Click();
		dialogHost.Find("textarea").Input("Over budget");
		Button(dialogHost, "Deny").Click();

		cut.WaitForAssertion(() => Assert.Contains("Denial recorded.", cut.Markup, StringComparison.Ordinal));
		Assert.Equal("Deny", ApprovalClient.LastDecision!.Decision);
		Assert.Equal("Over budget", ApprovalClient.LastDecision.Reason);
	}

	[Fact]
	public void CancelingTheConfirmation_SendsNothing()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Button(cut, "Approve").Click();
		Button(dialogHost, "Cancel").Click();

		Assert.DoesNotContain("decide:default:a-1", ApprovalClient.Calls);
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, "the approval was already decided or withdrawn")]
	[InlineData(HttpStatusCode.Gone, "the approval has expired")]
	[InlineData(HttpStatusCode.Forbidden, "you may not decide this approval")]
	[InlineData(HttpStatusCode.NotFound, "there is no such approval")]
	[InlineData(HttpStatusCode.InternalServerError, "It may or may not have been recorded")]
	public void ARefusedDecision_IsExplained(HttpStatusCode status, string explanation)
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());
		ApprovalClient.DecideResponse = FakeWorkflowApprovalApiClient.Respond<string>(status);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Button(cut, "Approve").Click();
		Button(dialogHost, "Approve").Click();

		cut.WaitForAssertion(() => Assert.Contains(explanation, cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void WithoutThePermissionToDecide_NoDecisionIsOffered()
	{
		Permissions.Granted.Remove(WorkflowApiPolicyNames.APPROVALS_DECIDE);
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains("Pay invoice 42?", cut.Markup, StringComparison.Ordinal);
		Assert.False(HasButton(cut, "Approve"));
		Assert.False(HasButton(cut, "Deny"));
	}

	[Theory]
	[InlineData(WorkflowApiPolicyNames.APPROVALS_READ, "You do not have permission to see approvals.")]
	[InlineData(WorkflowApiFeatureNames.APPROVALS, "does not offer approvals")]
	public void WithoutPermissionOrFeature_NothingIsReadOrShown(string missing, string explanation)
	{
		Permissions.Granted.Remove(missing);
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains(explanation, cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("Pay invoice 42?", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(ApprovalClient.Calls);
	}

	[Theory]
	[InlineData("Denied")]
	[InlineData("TimedOut")]
	[InlineData("Closed")]
	[InlineData("Approved")]
	public void ADecidedOrWithdrawnApproval_OffersNoDecision(string status)
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval(status: status));

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.False(HasButton(cut, "Approve"));
		Assert.False(HasButton(cut, "Deny"));
	}

	[Fact]
	public void AnExpiredApproval_OffersNoDecision()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(
			FakeWorkflowApprovalApiClient.Approval() with { ExpiresAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) });

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains("(expired)", cut.Markup, StringComparison.Ordinal);
		Assert.False(HasButton(cut, "Approve"));
	}

	[Theory]
	[InlineData("workflow/hubs/default/approvals?status=Denied", "Denied")]
	[InlineData("workflow/hubs/default/approvals?status=timedout", "TimedOut")]
	[InlineData("workflow/hubs/default/approvals?status=nonsense", "Pending")]
	[InlineData("workflow/hubs/default/approvals?status=All", null)]
	public void TheStatusOfTheAddress_IsWhatIsListed(string address, string? status)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		Render<ApprovalInboxView>();

		Assert.Equal(status, ApprovalClient.LastStatuses?.Single());
	}

	[Fact]
	public void TheGroupAndInstanceOfTheAddress_AreWhatIsListedAndAChangeReadsAnew()
	{
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		navigation.NavigateTo("workflow/hubs/default/approvals?group=finance&instance=order%2F42");
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();
		Assert.Equal(["finance"], ApprovalClient.LastGroupNames);
		Assert.Equal("order/42", ApprovalClient.LastInstanceId);

		navigation.NavigateTo("workflow/hubs/default/approvals");

		cut.WaitForAssertion(() => Assert.Null(ApprovalClient.LastGroupNames));
		Assert.Null(ApprovalClient.LastInstanceId);
	}

	[Fact]
	public async Task ApplyingAGroupFilter_PutsItIntoTheAddressAndReadsAnew()
	{
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();
		await cut.Find("[data-testid=approval-filter-group]").InputAsync("finance").ConfigureAwait(true);
		await cut.Find("form").SubmitAsync().ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["finance"], ApprovalClient.LastGroupNames));
		Assert.EndsWith("?group=finance", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	[Fact]
	public void AFailedRead_OffersToTryAgain()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Respond<WorkflowApprovalPageResponse>(HttpStatusCode.InternalServerError);
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();
		Assert.Contains("Could not load approvals (500).", cut.Markup, StringComparison.Ordinal);

		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval());
		Button(cut, "Try again").Click();

		cut.WaitForAssertion(() => Assert.Contains("Pay invoice 42?", cut.Markup, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, "Your session has ended.")]
	[InlineData(HttpStatusCode.Forbidden, "Access denied")]
	[InlineData(HttpStatusCode.NotImplemented, "Feature not available")]
	public void ARefusedRead_SaysWhy(HttpStatusCode status, string explanation)
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Respond<WorkflowApprovalPageResponse>(status);

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains(explanation, cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ATimeoutOfTheClient_SaysHowLongItWaited()
	{
		ApprovalClient.ListResponse = Failed(new HttpRequestException(
			"The workflow API did not answer within 30 seconds.",
			new WorkflowApiTimeoutException(TimeSpan.FromSeconds(30), null)));

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains("Could not load approvals: the workflow API did not answer within 30 seconds. Try again.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("could not be reached", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AnApiThatCannotBeReached_KeepsItsOldText()
	{
		ApprovalClient.ListResponse = Failed(new HttpRequestException("Connection refused."));

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains("Could not load approvals: the workflow API could not be reached.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("did not answer within", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void NoApproval_SaysThatNoneWaits()
	{
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Contains("No approval waits for your groups.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ChoosingAStatusAndAnInstance_PutsThemIntoTheAddress()
	{
		IRenderedComponent<OverlayProvider> overlays = RenderOverlays();
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		await cut.Find("[data-testid=approval-filter-status]").ClickAsync().ConfigureAwait(true);
		await cut.Find("[data-testid=approval-status-option-Denied]").ClickAsync().ConfigureAwait(true);
		await cut.Find("[data-testid=approval-filter-instance]").InputAsync("order-42").ConfigureAwait(true);
		await cut.Find("form").SubmitAsync().ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Denied"], ApprovalClient.LastStatuses));
		Assert.EndsWith("?status=Denied&instance=order-42", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(25 * 60, "Expires in 25 min")]
	[InlineData(60 * 60, "Expires in 60 min")]
	[InlineData(59, "Expires in 1 min")]
	[InlineData((60 * 60) + 1, null)]
	public void APendingApprovalThatExpiresWithinTheHour_SaysSo(int secondsLeft, string? warning)
	{
		ManualClock clock = UseClock();
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(
			FakeWorkflowApprovalApiClient.Approval() with { ExpiresAt = clock.GetUtcNow() + TimeSpan.FromSeconds(secondsLeft) });

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Equal(warning, cut.FindAll("[data-testid=approval-expiry-warning]").SingleOrDefault()?.TextContent.Trim());
	}

	[Fact]
	public void ADecidedApproval_IsNotWarnedAbout()
	{
		ManualClock clock = UseClock();
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(
			FakeWorkflowApprovalApiClient.Approval(status: "Approved") with { ExpiresAt = clock.GetUtcNow() + TimeSpan.FromMinutes(5) });

		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		Assert.Empty(cut.FindAll("[data-testid=approval-expiry-warning]"));
	}

	[Fact]
	public void WhileThePageStaysOpen_TheWarningAppearsAndTheDecisionGoesWithTheExpiry()
	{
		ManualClock clock = UseClock();
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(
			FakeWorkflowApprovalApiClient.Approval() with { ExpiresAt = clock.GetUtcNow() + TimeSpan.FromHours(2) });
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();
		Assert.Empty(cut.FindAll("[data-testid=approval-expiry-warning]"));

		clock.Advance(TimeSpan.FromMinutes(90));
		cut.WaitForAssertion(() => Assert.Equal("Expires in 30 min", cut.Find("[data-testid=approval-expiry-warning]").TextContent.Trim()));
		Assert.True(HasButton(cut, "Approve"));

		clock.Advance(TimeSpan.FromMinutes(30));

		cut.WaitForAssertion(() => Assert.False(HasButton(cut, "Approve")));
		Assert.Empty(cut.FindAll("[data-testid=approval-expiry-warning]"));
		Assert.Contains("(expired)", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void SortingByExpiry_OrdersTheLoadedRowsAndSaysSoWhileThereAreMore()
	{
		DateTimeOffset first = new(2999, 1, 1, 0, 0, 0, TimeSpan.Zero);
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Respond(
			HttpStatusCode.OK,
			new WorkflowApprovalPageResponse
			{
				Approvals =
				[
					FakeWorkflowApprovalApiClient.Approval("b") with { ExpiresAt = first.AddDays(1) },
					FakeWorkflowApprovalApiClient.Approval("c") with { ExpiresAt = first.AddDays(2) },
					FakeWorkflowApprovalApiClient.Approval("a") with { ExpiresAt = first },
				],
				ContinuationToken = "next",
			});
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();
		Assert.Equal(["b", "c", "a"], Reviewed(cut));
		Assert.Empty(cut.FindAll("[data-testid=approval-sort-note]"));

		cut.Find("[data-testid=record-sort]").Click();
		Assert.Equal(["a", "b", "c"], Reviewed(cut));
		Assert.Equal("Sorted by expiry among the loaded approvals only.", cut.Find("[data-testid=approval-sort-note]").TextContent);

		cut.Find("[data-testid=record-sort]").Click();
		Assert.Equal(["c", "b", "a"], Reviewed(cut));

		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(
			FakeWorkflowApprovalApiClient.Approval("d") with { ExpiresAt = first.AddDays(3) });
		Button(cut, "Load more").Click();

		cut.WaitForAssertion(() => Assert.Equal(["d", "c", "b", "a"], Reviewed(cut)));
		Assert.Empty(cut.FindAll("[data-testid=approval-sort-note]"));
	}

	// The ids of the approvals in the order of the rows, taken from the links to them.
	private static IEnumerable<string> Reviewed(IRenderedComponent<ApprovalInboxView> cut)
		=> cut.FindAll("a")
			.Select(static link => link.GetAttribute("href")!)
			.Where(static href => href.StartsWith("workflow/hubs/default/approvals/", StringComparison.Ordinal))
			.Select(static href => href["workflow/hubs/default/approvals/".Length..]);

	private ManualClock UseClock()
	{
		ManualClock clock = new(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero));
		Services.AddSingleton<TimeProvider>(clock);
		return clock;
	}

	/// <summary>Builds what the generated client returns when the transport fails: no status, and the failure in <c>Error</c>.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<WorkflowApprovalPageResponse> Failed(Exception transport)
	{
		HttpRequestMessage request = new();
		RefitSettings settings = new();
		ApiRequestException error = new(request, HttpMethod.Get, settings, transport);

		return new(request, null!, default!, settings, error);
	}

	[Fact]
	public void LoadingMore_ContinuesFromTheToken()
	{
		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Respond(
			HttpStatusCode.OK,
			new WorkflowApprovalPageResponse { Approvals = [FakeWorkflowApprovalApiClient.Approval()], ContinuationToken = "next" });
		IRenderedComponent<ApprovalInboxView> cut = Render<ApprovalInboxView>();

		ApprovalClient.ListResponse = FakeWorkflowApprovalApiClient.Page(FakeWorkflowApprovalApiClient.Approval("a-2"));
		Button(cut, "Load more").Click();

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/approvals/a-2"));
		Assert.Equal("next", ApprovalClient.LastContinuationToken);
		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/approvals/a-1");
		Assert.False(HasButton(cut, "Load more"));
	}
}
