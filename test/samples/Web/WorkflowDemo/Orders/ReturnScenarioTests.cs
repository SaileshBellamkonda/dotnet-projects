// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>Returns run end to end, with approvals decided over REST as the screens do it, and the inventory entity.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReturnScenarioTests(DemoFixture fixture)
{
	[Fact]
	public async Task AnApprovedReturn_IsRefundedAndPutBackInStockOnceTheParcelArrives()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string sku = DemoHubDriver.NewId();
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id, Sku = sku, Quantity = 3, Amount = 250 });

		WorkflowApprovalResponse approval = await PendingApprovalAsync(orders, id);
		using ApiResponse<string> decided = await orders.Approvals.DecideApprovalAsync(
			DemoHubs.ORDERS, approval.ApprovalId, new DecideApprovalRequest { Decision = "Approve" }, TestContext.Current.CancellationToken);
		Assert.True(decided.IsSuccessStatusCode, decided.Error?.Message);

		await orders.Client.RaiseEventAsync(id, ReturnAndRefundWorkflow.RECEIVED_EVENT, new ParcelReceipt("intact"), TestContext.Current.CancellationToken);
		ReturnDecision result = await orders.ResultAsync<ReturnDecision>(id);

		Assert.Equal(ReturnOutcome.Refunded, result.Outcome);
		Assert.Equal(InventoryEntity.OPENING_STOCK, result.StockBefore);
		Assert.Equal(InventoryEntity.OPENING_STOCK + 3, result.StockOnHand);

		using ApiResponse<EntityResponse> entity = await orders.Api.GetEntityAsync(DemoHubs.ORDERS, InventoryEntity.NAME, sku, includeState: true, TestContext.Current.CancellationToken);
		Assert.Equal(
			new StockState(InventoryEntity.OPENING_STOCK + 3),
			JsonPayloadSerializer.Default.Deserialize(entity.Content!.State, typeof(StockState)));

		using ApiResponse<WorkflowApprovalResponse> closed = await orders.Approvals.GetApprovalAsync(DemoHubs.ORDERS, approval.ApprovalId, TestContext.Current.CancellationToken);
		Assert.Equal(DemoApprovalUserResolver.USER_ID, closed.Content!.DecidedBy);
	}

	[Fact]
	public async Task ADeniedReturn_EndsWithTheReason()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id, Amount = 250 });

		WorkflowApprovalResponse approval = await PendingApprovalAsync(orders, id);
		using ApiResponse<string> decided = await orders.Approvals.DecideApprovalAsync(
			DemoHubs.ORDERS, approval.ApprovalId, new DecideApprovalRequest { Decision = "Deny", Reason = "Worn" }, TestContext.Current.CancellationToken);
		Assert.True(decided.IsSuccessStatusCode, decided.Error?.Message);

		ReturnDecision result = await orders.ResultAsync<ReturnDecision>(id);

		Assert.Equal(ReturnOutcome.Denied, result.Outcome);
		Assert.Equal("Worn", result.Reason);
		Assert.Null(result.StockOnHand);
	}

	[Fact]
	public async Task AnApprovalNobodyDecides_TimesOut()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id, Amount = 250, ApprovalTimeoutSeconds = 2 });

		ReturnDecision result = await orders.ResultAsync<ReturnDecision>(id);

		Assert.Equal(ReturnOutcome.ApprovalTimedOut, result.Outcome);
	}

	[Fact]
	public async Task ASmallReturn_AsksNobodyAndWaitsForTheParcelOnly()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id, Sku = DemoHubDriver.NewId() });
		await orders.UntilStageAsync(id, ReturnAndRefundWorkflow.RECEIVED_EVENT);

		using ApiResponse<WorkflowApprovalPageResponse> approvals = await orders.Approvals.ListApprovalsAsync(DemoHubs.ORDERS, instanceId: id, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Empty(approvals.Content!.Approvals);

		await orders.Client.RaiseEventAsync(id, ReturnAndRefundWorkflow.RECEIVED_EVENT, input: null, TestContext.Current.CancellationToken);
		Assert.Equal(ReturnOutcome.Refunded, (await orders.ResultAsync<ReturnDecision>(id)).Outcome);
	}

	[Fact]
	public async Task AParcelThatNeverArrives_EndsTheReturnWhenItsTimeIsUp()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id, ParcelTimeoutSeconds = 2 });

		ReturnDecision result = await orders.ResultAsync<ReturnDecision>(id);

		Assert.Equal(ReturnOutcome.NeverReceived, result.Outcome);
	}

	private static async Task<WorkflowApprovalResponse> PendingApprovalAsync(DemoHubDriver orders, string instanceId)
	{
		Stopwatch waited = Stopwatch.StartNew();
		while (waited.Elapsed < TimeSpan.FromSeconds(90))
		{
			using ApiResponse<WorkflowApprovalPageResponse> page = await orders.Approvals
				.ListApprovalsAsync(DemoHubs.ORDERS, instanceId: instanceId, cancellationToken: TestContext.Current.CancellationToken)
				.ConfigureAwait(false);
			if (page.Content?.Approvals is [WorkflowApprovalResponse approval, ..])
			{
				return approval;
			}

			await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		throw new TimeoutException($"No approval was asked for {instanceId}.");
	}
}
