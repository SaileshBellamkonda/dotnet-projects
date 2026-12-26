// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowWorker;

/// <summary>
/// Tests the purchase approval of the worker sample in a <see cref="WorkflowTestEnvironment"/>, which runs the workflow on an
/// in-memory store and skips the time it waits. Only the workflow is registered: the connections and the HTTP store of the
/// sample play no part in the approval.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PurchaseApprovalWorkflowTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Purchase_ThatAnApproverApproves_CompletesWithTheDecision()
	{
		WorkflowTestEnvironment environment = await StartEnvironmentAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instanceId = await StartPurchaseAsync(environment).ConfigureAwait(true);

			// Run until the workflow waits for its decision, then decide, then wait for the end.
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			await ApproveAsync(environment, instanceId).ConfigureAwait(true);
			PurchaseDecision decision = await WaitForDecisionAsync(environment, instanceId).ConfigureAwait(true);

			Assert.Equal(ApprovalDecision.Approve, decision.Decision);
			Assert.Equal("Within the budget", decision.Reason);
		}
	}

	[Fact]
	public async Task Purchase_ThatNobodyDecides_TimesOutAfterSevenDays()
	{
		WorkflowTestEnvironment environment = await StartEnvironmentAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			DateTimeOffset started = environment.UtcNow;
			string instanceId = await StartPurchaseAsync(environment).ConfigureAwait(true);

			// The environment moves its clock to the deadline instead of waiting for it.
			PurchaseDecision decision = await WaitForDecisionAsync(environment, instanceId).ConfigureAwait(true);

			Assert.Equal(ApprovalDecision.TimeOut, decision.Decision);
			Assert.True(environment.UtcNow - started >= TimeSpan.FromDays(7), $"The clock moved by {environment.UtcNow - started} only.");
		}
	}

	[Fact]
	public async Task History_OfAnApprovedPurchase_ReplaysDeterministically()
	{
		WorkflowTestEnvironment environment = await StartEnvironmentAsync().ConfigureAwait(true);
		await using (environment.ConfigureAwait(true))
		{
			string instanceId = await StartPurchaseAsync(environment).ConfigureAwait(true);
			await environment.RunToIdleAsync(Ct).ConfigureAwait(true);
			await ApproveAsync(environment, instanceId).ConfigureAwait(true);
			await WaitForDecisionAsync(environment, instanceId).ConfigureAwait(true);

			// Keep such a history as a file to find out that a change of the workflow no longer fits the instances already running.
			WorkflowHistory history = await environment.ExportHistoryAsync(instanceId, Ct).ConfigureAwait(true);

			new WorkflowReplayer(static builder => builder.AddAnnotatedWorkflowsFrom(typeof(PurchaseApprovalWorkflow)))
				.Replay(history)
				.EnsureDeterministic();
		}
	}

	private static Task<WorkflowTestEnvironment> StartEnvironmentAsync()
		=> WorkflowTestEnvironment.StartAsync(
			static builder => builder.AddAnnotatedWorkflowsFrom(typeof(PurchaseApprovalWorkflow)),
			cancellationToken: Ct);

	private static async Task<string> StartPurchaseAsync(WorkflowTestEnvironment environment)
	{
		WorkflowInstanceId instance = await environment.Client.StartWorkflowAsync(
			nameof(PurchaseApprovalWorkflow), "V1", new PurchaseRequest { Description = "A new laptop" }, Ct).ConfigureAwait(true);

		return instance.InstanceId;
	}

	private static async Task ApproveAsync(WorkflowTestEnvironment environment, string instanceId)
	{
		WorkflowApprovalQueryResult pending = await environment.Client.QueryApprovalsAsync(
			new WorkflowApprovalQuery { InstanceId = instanceId, Statuses = [WorkflowApprovalStatus.Pending] }, Ct).ConfigureAwait(true);

		await environment.Client.ResolveApprovalAsync(
			Assert.Single(pending.Approvals).Request.ApprovalId, new ApprovalResult(ApprovalDecision.Approve, "Within the budget"), "lead", Ct).ConfigureAwait(true);
	}

	private static async Task<PurchaseDecision> WaitForDecisionAsync(WorkflowTestEnvironment environment, string instanceId)
	{
		WorkflowSnapshot state = await environment.WaitForCompletionAsync(instanceId, Ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		return Assert.IsType<PurchaseDecision>(
			environment.Services.GetRequiredService<IPayloadSerializer>().Deserialize(state.Output, typeof(PurchaseDecision)));
	}
}
