// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>Covers the screen of one approval.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApprovalDetailViewTests : ApprovalsUiTestContext
{
	[Fact]
	public void AnApproval_IsShownWithGroupDescriptionAndExpiry()
	{
		WorkflowApprovalResponse approval = FakeWorkflowApprovalApiClient.Approval() with { Description = "<b>Pay</b>" };
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, approval);

		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.Contains("get:default:a-1", ApprovalClient.Calls);
		Assert.Contains("finance", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("<b>Pay</b>", cut.Find(".wf-approval-description").TextContent);
		Assert.Empty(cut.FindAll(".wf-approval-description b"));
		Assert.NotEmpty(cut.FindAll($"time[datetime='{approval.ExpiresAt.ToString("O", CultureInfo.InvariantCulture)}']"));
		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/instances/order-42?execution=e1");
		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/approvals");
		Assert.True(HasButton(cut, "Approve"));
		Assert.True(HasButton(cut, "Deny"));
	}

	[Fact]
	public void TheRunOfAnInstanceWithoutAPageOfItsOwn_IsLinkedToTheListFilteredByItsId()
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(
			HttpStatusCode.OK,
			FakeWorkflowApprovalApiClient.Approval() with { InstanceId = "a/../b" });

		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/instances?id=a%2F..%2Fb");
	}

	[Fact]
	public void AnExpiredApproval_OffersNoDecision_AndSaysTheWorkflowRecordsItAsTimedOut()
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(
			HttpStatusCode.OK,
			FakeWorkflowApprovalApiClient.Approval() with { ExpiresAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) });

		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.False(HasButton(cut, "Approve"));
		Assert.False(HasButton(cut, "Deny"));
		Assert.Contains("It has expired and can no longer be decided. The workflow records it as timed out.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("Timeout handled by", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void Denying_SendsTheReasonAndShowsWhatBecameOfTheApproval()
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Button(cut, "Deny").Click();
		dialogHost.Find("textarea").Input("Over budget");
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(
			HttpStatusCode.OK,
			FakeWorkflowApprovalApiClient.Approval(status: "Denied") with { Reason = "Over budget", DecidedBy = "alice" });
		Button(dialogHost, "Deny").Click();

		cut.WaitForAssertion(() => Assert.Equal("Over budget", cut.Find(".wf-approval-reason").TextContent));
		Assert.Equal("Deny", ApprovalClient.LastDecision!.Decision);
		Assert.Equal("Over budget", ApprovalClient.LastDecision.Reason);
		Assert.Contains("alice", cut.Markup, StringComparison.Ordinal);
		Assert.False(HasButton(cut, "Approve"));
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, "the approval was already decided or withdrawn")]
	[InlineData(HttpStatusCode.Gone, "the approval has expired")]
	public void ADecisionThatCameTooLate_IsExplained(HttpStatusCode status, string explanation)
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());
		ApprovalClient.DecideResponse = FakeWorkflowApprovalApiClient.Respond<string>(status);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Button(cut, "Approve").Click();
		Button(dialogHost, "Approve").Click();

		cut.WaitForAssertion(() => Assert.Contains(explanation, cut.Markup, StringComparison.Ordinal));
	}

	// What a rewind or a re-run leaves behind: it is not pending, and the new request is among the instance's pending ones.
	[Fact]
	public void AClosedApproval_IsExplainedAndOffersNoDecision()
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval(status: "Closed"));

		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.Contains("Closed without a decision", cut.Markup, StringComparison.Ordinal);
		Assert.Contains(cut.FindAll("a"), link => link.GetAttribute("href") == "workflow/hubs/default/approvals?instance=order-42");
		Assert.False(HasButton(cut, "Approve"));
		Assert.False(HasButton(cut, "Deny"));
	}

	[Fact]
	public void WithoutThePermissionToDecide_TheApprovalIsShownWithoutDecisions()
	{
		Permissions.Granted.Remove(WorkflowApiPolicyNames.APPROVALS_DECIDE);
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());

		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.Contains("You may see this approval but not decide it.", cut.Markup, StringComparison.Ordinal);
		Assert.False(HasButton(cut, "Approve"));
	}

	[Theory]
	[InlineData(WorkflowApiPolicyNames.APPROVALS_READ)]
	[InlineData(WorkflowApiFeatureNames.APPROVALS)]
	public void WithoutPermissionOrFeature_TheApprovalIsNotRead(string missing)
	{
		Permissions.Granted.Remove(missing);

		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.Empty(ApprovalClient.Calls);
		Assert.False(HasButton(cut, "Approve"));
	}

	[Fact]
	public void AnUnknownApproval_IsNotFound()
	{
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();

		Assert.Contains("There is no such approval among those of your groups.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void WhenThePermissionsCannotBeRead_TheScreenOffersToTryAgain()
	{
		Permissions.Failure = new HttpRequestException("no discovery", null, HttpStatusCode.InternalServerError);
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();
		Assert.Contains("Could not check your permissions (500).", cut.Markup, StringComparison.Ordinal);

		Permissions.Failure = null;
		Button(cut, "Try again").Click();

		cut.WaitForAssertion(() => Assert.Contains("Pay invoice 42?", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "A click returns while its handler waits for the dialog; the awaited form would wait for the handler.")]
	public async Task AChangeOfTheQuery_LeavesTheDecisionDialogOpen()
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();
		Button(cut, "Approve").Click();
		dialogHost.WaitForElement("[role=dialog]");
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

		await dialogHost.InvokeAsync(() => navigation.NavigateTo(navigation.Uri + "?group=finance")).ConfigureAwait(true);
		Button(dialogHost, "Approve").Click();

		cut.WaitForAssertion(() => Assert.Equal("Approve", ApprovalClient.LastDecision?.Decision));
	}

	[Fact]
	public async Task ADecisionThatAnswersAfterTheMove_SaysNothingAboutTheOtherApproval()
	{
		TaskCompletionSource<ApiResponse<string>> first = new();
		ApprovalClient.DecidePending = first.Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();
		Approve(cut, dialogHost);
		MoveTo(cut, "a-2");
		int calls = ApprovalClient.Calls.Count;

		await CompleteAsync(cut, first).ConfigureAwait(true);

		Assert.Empty(cut.FindAll("[data-testid=approval-notice]"));
		Assert.Equal(calls, ApprovalClient.Calls.Count);
	}

	[Fact]
	public async Task ADecisionUnderWayForAnApprovalLeftBehind_DoesNotHoldTheButtonsOfAnother()
	{
		TaskCompletionSource<ApiResponse<string>> first = new();
		ApprovalClient.DecidePending = first.Task;
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval());
		IRenderedComponent<ApprovalDetailView> cut = RenderDetail();
		Approve(cut, dialogHost);

		MoveTo(cut, "a-2");

		Assert.False(Button(cut, "Approve").HasAttribute("disabled"));

		// The second approval's own decision is under way, which the answer for the first leaves as it is.
		ApprovalClient.DecidePending = new TaskCompletionSource<ApiResponse<string>>().Task;
		Approve(cut, dialogHost);
		cut.WaitForAssertion(() => Assert.Contains("decide:default:a-2", ApprovalClient.Calls));

		await CompleteAsync(cut, first).ConfigureAwait(true);

		Assert.True(Button(cut, "Approve").HasAttribute("disabled"));
	}

	private static void Approve(IRenderedComponent<ApprovalDetailView> cut, IRenderedComponent<OverlayProvider> dialogHost)
	{
		Button(cut, "Approve").Click();
		dialogHost.WaitForElement("[role=dialog]");
		Button(dialogHost, "Approve").Click();
		dialogHost.WaitForAssertion(() => Assert.Empty(dialogHost.FindAll("[role=dialog]")));
	}

	private void MoveTo(IRenderedComponent<ApprovalDetailView> cut, string approvalId)
	{
		ApprovalClient.GetResponse = FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.OK, FakeWorkflowApprovalApiClient.Approval(approvalId));
		cut.Render(parameters => parameters.Add(view => view.ApprovalId, approvalId));
	}

	// Completes a held decision and waits for the render that ends the handler, whether it took the answer or dropped it.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response is handed to the component under test.")]
	private static async Task CompleteAsync(IRenderedComponent<ApprovalDetailView> cut, TaskCompletionSource<ApiResponse<string>> held)
	{
		int renders = cut.RenderCount;
		held.SetResult(FakeWorkflowApprovalApiClient.Respond(HttpStatusCode.Accepted, string.Empty));
		await cut.WaitForStateAsync(() => cut.RenderCount > renders).ConfigureAwait(true);
	}

	private IRenderedComponent<ApprovalDetailView> RenderDetail()
		=> Render<ApprovalDetailView>(parameters => parameters.Add(view => view.ApprovalId, "a-1"));
}
