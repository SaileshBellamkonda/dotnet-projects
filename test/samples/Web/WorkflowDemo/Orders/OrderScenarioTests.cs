// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>Orders run end to end by the demo's own worker.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrderScenarioTests(DemoFixture fixture)
{
	[Fact]
	public async Task AnOrder_IsShippedOnceTheCarrierTookEveryParcel()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(OrderFulfilmentWorkflow.NAME, id, new OrderInput { OrderId = id, Lines = [new("book", 1), new("pen", 2)] });

		await PickUpAsync(orders, id, parcels: 2);
		OrderResult result = await orders.ResultAsync<OrderResult>(id);

		Assert.Equal(OrderOutcome.Shipped, result.Outcome);
		Assert.Equal(2, result.TrackingNumbers.Count);
		Assert.Equal(1, result.PaymentAttempts);
	}

	[Fact]
	public async Task ShipmentsAreHidden_FromTheListOfInstances()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(OrderFulfilmentWorkflow.NAME, id, new OrderInput { OrderId = id });

		WorkflowInstanceResponse parcel = Assert.Single(await orders.ChildrenAsync(id, 1));
		using ApiResponse<WorkflowPageResponse> listed = await orders.Api.ListWorkflowsAsync(DemoHubs.ORDERS, instanceIdPrefix: parcel.InstanceId, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Empty(listed.Content!.Instances);
		using ApiResponse<WorkflowPageResponse> asked = await orders.Api.ListWorkflowsAsync(DemoHubs.ORDERS, instanceIdPrefix: parcel.InstanceId, includeHidden: true, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Single(asked.Content!.Instances);
		await orders.Client.RaiseEventAsync(parcel.InstanceId, ShipmentWorkflow.PICKED_UP_EVENT, new CarrierPickup("test"), TestContext.Current.CancellationToken);
		await orders.ResultAsync<OrderResult>(id);
	}

	[Fact]
	public async Task AFailedCharge_IsRetried()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId("-retry");
		await orders.StartAsync(OrderFulfilmentWorkflow.NAME, id, new OrderInput { OrderId = id });

		await PickUpAsync(orders, id, parcels: 1);
		OrderResult result = await orders.ResultAsync<OrderResult>(id);

		Assert.Equal(OrderOutcome.Shipped, result.Outcome);
		Assert.Equal(2, result.PaymentAttempts);
	}

	[Fact]
	public async Task AnOrderThatCannotBeShipped_IsRefundedAndPutBack()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId("-fail");
		await orders.StartAsync(OrderFulfilmentWorkflow.NAME, id, new OrderInput { OrderId = id });

		OrderResult result = await orders.ResultAsync<OrderResult>(id);

		Assert.Equal(OrderOutcome.Cancelled, result.Outcome);
		Assert.Equal(["Inventory.PickItems", "Payments.Charge", "Payments.Refund", "Inventory.ReturnItems", "Notifications.Customer"], await StepsAsync(orders, id));
	}

	[Fact]
	public async Task AParcelNobodyPicksUp_CancelsTheOrderWhenItsTimeIsUp()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(OrderFulfilmentWorkflow.NAME, id, new OrderInput { OrderId = id, PickupTimeoutSeconds = 2 });

		OrderResult result = await orders.ResultAsync<OrderResult>(id);

		Assert.Equal(OrderOutcome.Cancelled, result.Outcome);
		Assert.Contains("carrier", result.Reason, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("Payments.Refund", await StepsAsync(orders, id));
	}

	[Fact]
	public async Task TheOrderFingerprint_IsInTheConfirmationAndNowhereElseInTheHistory()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(OrderFulfilmentWorkflow.NAME, id, new OrderInput { OrderId = id });
		await PickUpAsync(orders, id, parcels: 1);
		await orders.ResultAsync<OrderResult>(id);

		IReadOnlyList<WorkflowHistoryEventResponse> history = await HistoryAsync(orders, id);

		WorkflowHistoryEventResponse confirmation = Assert.Single(history, static record =>
			record.EventType == "StepScheduled" && record.Raw!.Value.GetProperty("name").GetString() == "Notifications.Customer");
		string fingerprint = OrderDecisionTests.Fingerprint(confirmation.Raw!.Value.GetProperty("input").GetString())!;
		Assert.Matches("^[0-9a-f]{64}$", fingerprint);
		IReadOnlyList<WorkflowHistoryEventResponse> summary = await HistoryAsync(orders, id, summary: true);
		Assert.All(
			history.Concat(summary).Where(record => record.SequenceNumber != confirmation.SequenceNumber),
			record => Assert.DoesNotContain(fingerprint, record.Raw!.Value.GetRawText(), StringComparison.Ordinal));
	}

	private static async Task PickUpAsync(DemoHubDriver orders, string id, int parcels)
	{
		foreach (WorkflowInstanceResponse parcel in await orders.ChildrenAsync(id, parcels).ConfigureAwait(false))
		{
			await orders.Client.RaiseEventAsync(parcel.InstanceId, ShipmentWorkflow.PICKED_UP_EVENT, new CarrierPickup("test"), TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	// The names of the steps the instance scheduled, in the order of its history.
	private static async Task<List<string>> StepsAsync(DemoHubDriver orders, string id)
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = await HistoryAsync(orders, id).ConfigureAwait(false);

		return [.. history.Where(static record => record.EventType == "StepScheduled").Select(static record => record.Raw!.Value.GetProperty("name").GetString()!)];
	}

	// The whole history of the instance's current execution, as the REST API answers it, in full or as a summary.
	private static async Task<IReadOnlyList<WorkflowHistoryEventResponse>> HistoryAsync(DemoHubDriver orders, string id, bool? summary = null)
	{
		WorkflowSnapshot state = (await orders.Client.GetStateAsync(id, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false))!;
		using ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> history = await orders.Api
			.GetWorkflowHistoryPageAsync(orders.Hub, id, state.Instance.ExecutionId!, summary: summary, cancellationToken: TestContext.Current.CancellationToken)
			.ConfigureAwait(false);

		return history.Content!;
	}
}
