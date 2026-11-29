// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The approval demo of the samples in a real browser, in both render modes: the purchase workflow of the sample worker
/// asks for an approval, the inbox of the shell sample approves it over the sample workflow API, and the workflow
/// completes with that decision. The API checks every token, and records the signed-in user as who decided.
/// </summary>
/// <remarks>Needs a Docker engine for PostgreSQL; it skips where none answers.</remarks>
[Collection(nameof(ShellBrowserCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellApprovalTests
{
	private const string INSTANCE_ID = "demo-purchase-1";

	// What the "approvals demo" launch profile of the shell sample asks for, without starting workflows.
	private const string API_SCOPES = "workflow.discovery.read workflow.workflows.list workflow.workflows.read workflow.logs.read workflow.approvals.read workflow.approvals.decide";

	private static readonly TimeSpan _workflowTimeout = TimeSpan.FromSeconds(60);
	private static readonly By _approvalsLink = By.CssSelector("nav[aria-label='Main'] a[href='workflow/hubs/default/approvals']");
	private static readonly By _approve = By.CssSelector($"main button[aria-label='Approve for demo-approvers, instance {INSTANCE_ID}']");
	private static readonly By _confirm = By.XPath("//*[@role='dialog']//button[normalize-space(.)='Approve']");

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARequestedApproval_IsApprovedInTheInbox_AndTheWorkflowCompletesWithIt(UiRenderMode renderMode)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(cancellationToken).ConfigureAwait(true);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine answers.");

		ShellIdentityProvider identityProvider = ShellIdentityProvider.Start();
		await using (identityProvider.ConfigureAwait(true))
		{
			SampleWorkflowStack stack = await SampleWorkflowStack.StartAsync(identityProvider, cancellationToken).ConfigureAwait(true);
			await using (stack.ConfigureAwait(true))
			{
				await stack.Client
					.StartWorkflowAsync(INSTANCE_ID, "PurchaseApprovalWorkflow", "V1", new Web.WorkflowWorker.PurchaseRequest { Description = "Buy 3 laptops for the support team." }, cancellationToken)
					.ConfigureAwait(true);
				// The inbox reads once, so the approval has to be there before it is opened.
				await WaitForPendingApprovalAsync(stack.Approvals, cancellationToken).ConfigureAwait(true);

				ShellAppHost host = ShellAppHost.Start(renderMode, stack.ApiAddress, identityProvider, API_SCOPES);
				await using (host.ConfigureAwait(true))
				{
					using ShellBrowser browser = new(host);
					await browser.OpenAsync("/reports").ConfigureAwait(true);
					browser.WaitForInteractiveReports(renderMode);
					browser.WaitUntil(() => browser.IsShown(_approvalsLink), "the approvals entry in the navigation");

					browser.Click(_approvalsLink);
					browser.WaitForHeading("Approvals");
					browser.WaitUntil(() => browser.IsShown(_approve), "the pending approval");
					browser.ClickUntil(_approve, () => browser.IsShown(_confirm), "the confirmation");
					browser.Click(_confirm);

					browser.WaitUntil(
						() => browser.Text(By.TagName("main")).Contains("Approval recorded.", StringComparison.Ordinal),
						"the recorded decision");
					browser.WaitUntil(() => !browser.IsShown(_approve), "the approval to leave the pending ones");
				}

				WorkflowSnapshot? completed = await stack.Client
					.WaitForCompletionAsync(INSTANCE_ID, executionId: null, _workflowTimeout, cancellationToken)
					.ConfigureAwait(true);

				Assert.NotNull(completed);
				Assert.Equal(WorkflowStatus.Completed, completed.Status);
				Web.WorkflowWorker.PurchaseDecision decision = Assert.IsType<Web.WorkflowWorker.PurchaseDecision>(
					JsonPayloadSerializer.Default.Deserialize(completed.Output, typeof(Web.WorkflowWorker.PurchaseDecision)));
				Assert.Equal(ApprovalDecision.Approve, decision.Decision);

				WorkflowApprovalQueryResult approvals = await stack.Approvals
					.QueryApprovalsAsync(new WorkflowApprovalQuery { InstanceId = INSTANCE_ID }, cancellationToken)
					.ConfigureAwait(true);
				Assert.Equal(ShellAppHost.USER_SUBJECT, Assert.Single(approvals.Approvals).DecidedBy);
			}
		}
	}

	private static async Task WaitForPendingApprovalAsync(IWorkflowApprovalStore approvals, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(_workflowTimeout);
		WorkflowApprovalQuery query = new() { InstanceId = INSTANCE_ID, Statuses = [WorkflowApprovalStatus.Pending] };

		while ((await approvals.QueryApprovalsAsync(query, limit.Token).ConfigureAwait(true)).Approvals.Count == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(200), limit.Token).ConfigureAwait(true);
		}
	}
}
