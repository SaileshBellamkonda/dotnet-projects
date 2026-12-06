// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>What the order workflows decide, replayed from a history written here: no database and no worker.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrderDecisionTests
{
	private static readonly WorkflowInstanceId _instance = new() { InstanceId = "order-1", ExecutionId = "execution-1" };

	private static readonly OrderInput _order = new() { OrderId = "order-1", Lines = [new("book", 1), new("pen", 2)] };

	[Fact]
	public void AFreshOrder_PicksTheItemsFirst()
	{
		ScheduleStepAction step = Assert.IsType<ScheduleStepAction>(Assert.Single(Replay(new OrderFulfilmentWorkflow(), _order)));

		Assert.Equal("Inventory.PickItems", step.Name);
	}

	[Fact]
	public void AfterPicking_ItChargesWithAKeyThatReplayRepeats()
	{
		WorkflowEvent[] picked = [Scheduled(0, "Inventory.PickItems"), Completed(0, 3)];

		ScheduleStepAction first = Assert.IsType<ScheduleStepAction>(Assert.Single(Replay(new OrderFulfilmentWorkflow(), _order, picked)));
		ScheduleStepAction again = Assert.IsType<ScheduleStepAction>(Assert.Single(Replay(new OrderFulfilmentWorkflow(), _order, picked)));

		Assert.Equal("Payments.Charge", first.Name);
		Assert.Equal(first.Input, again.Input);
	}

	[Fact]
	public void AfterTheCharge_ItStartsAHiddenShipmentForEachLine()
	{
		IReadOnlyList<WorkflowAction> actions = Replay(new OrderFulfilmentWorkflow(), _order, Charged());

		Assert.Equal(2, actions.Count);
		Assert.All(actions, static action =>
		{
			CreateSubWorkflowAction shipment = Assert.IsType<CreateSubWorkflowAction>(action);
			Assert.Equal(ShipmentWorkflow.NAME, shipment.Name);
			Assert.True(shipment.IsHidden);
		});
	}

	[Fact]
	public void WhenAShipmentFails_ItRefunds()
	{
		IReadOnlyList<WorkflowAction> actions = Replay(new OrderFulfilmentWorkflow(), _order,
		[
			.. Charged(),
			Created(3), Created(4),
			new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = 3 },
			new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = 4 },
		]);

		ScheduleStepAction step = Assert.IsType<ScheduleStepAction>(Assert.Single(actions));
		Assert.Equal("Payments.Refund", step.Name);
	}

	[Fact]
	public void WhenNoCarrierTookAParcel_ItRefunds()
	{
		IReadOnlyList<WorkflowAction> actions = Replay(new OrderFulfilmentWorkflow(), _order,
		[
			.. Charged(),
			Created(3), Created(4),
			Shipped(3, pickedUp: true), Shipped(4, pickedUp: false),
		]);

		Assert.Equal("Payments.Refund", Assert.IsType<ScheduleStepAction>(Assert.Single(actions)).Name);
	}

	[Fact]
	public void WhenEveryParcelLeft_ItTellsTheCustomerWithTheOrderFingerprint()
	{
		IReadOnlyList<WorkflowAction> actions = Replay(new OrderFulfilmentWorkflow(), _order, AllShipped());

		ScheduleStepAction step = Assert.IsType<ScheduleStepAction>(Assert.Single(actions));
		Assert.Equal("Notifications.Customer", step.Name);
		Assert.Matches("^[0-9a-f]{64}$", Fingerprint(step.Input));
	}

	[Fact]
	public void TheFingerprintHistoryHolds_IsTheOneTheCustomerIsGiven()
	{
		TurnStartedRecord turn = new()
		{
			EventId = -1,
			GlobalResults = [new() { TaskId = 1, Step = WorkflowGlobalSteps.HASH, Name = OrderFulfilmentWorkflow.FINGERPRINT_CALL, Result = "altered" }],
		};

		IReadOnlyList<WorkflowAction> actions = Replay(new OrderFulfilmentWorkflow(), _order, [turn, .. AllShipped()]);

		Assert.Equal("altered", Fingerprint(Assert.IsType<ScheduleStepAction>(Assert.Single(actions)).Input));
	}

	[Fact]
	public void AShipment_BooksThenWaitsForTheCarrierWithATimeout()
	{
		ShipmentInput parcel = new() { OrderId = "order-1", Sku = "book", PickupTimeoutSeconds = 60 };

		IReadOnlyList<WorkflowAction> actions = Replay(new ShipmentWorkflow(), parcel,
			Scheduled(0, "Shipping.CreateLabel"), Completed(0, "TRK-1"));

		Assert.IsType<CreateTimerAction>(Assert.Single(actions));
	}

	private static IReadOnlyList<WorkflowAction> Replay(WorkflowDefinition workflow, BaseInput input, params WorkflowEvent[] history)
	{
		List<WorkflowEvent> events =
		[
			new TurnStartedRecord { EventId = -1 },
			new ExecutionStartedRecord { EventId = -1, Instance = _instance, Input = JsonPayloadSerializer.Default.Serialize(input) },
			.. history,
		];

		return new WorkflowReplayExecutor(new WorkflowReplayState(events), workflow).Execute();
	}

	/// <summary>The fingerprint in the input of a step that tells a customer something.</summary>
	internal static string? Fingerprint(string? input)
		=> Assert.Single((CustomerNotice[])JsonPayloadSerializer.Default.Deserialize(input, typeof(CustomerNotice[]))!).Fingerprint;

	private static StepScheduledRecord Scheduled(int id, string name) => new() { EventId = id, Name = name };

	private static StepCompletedRecord Completed(int taskId, object result)
		=> new() { EventId = -1, TaskScheduledId = taskId, Result = JsonPayloadSerializer.Default.Serialize(result) };

	private static WorkflowEvent[] Charged() =>
	[
		Scheduled(0, "Inventory.PickItems"),
		Completed(0, 3),
		// Task id 1 is the order fingerprint, which has no record of its own: replay computes it where none is held.
		Scheduled(2, "Payments.Charge"),
		Completed(2, new PaymentReceipt("pay-1", 1)),
	];

	private static WorkflowEvent[] AllShipped() =>
	[
		.. Charged(),
		Created(3), Created(4),
		Shipped(3, pickedUp: true), Shipped(4, pickedUp: true),
	];

	private static SubWorkflowCreatedRecord Created(int id) => new() { EventId = id, Name = ShipmentWorkflow.NAME, InstanceId = $"execution-1:{id}" };

	private static SubWorkflowCompletedRecord Shipped(int taskId, bool pickedUp) => new()
	{
		EventId = -1,
		TaskScheduledId = taskId,
		Result = JsonPayloadSerializer.Default.Serialize(new ShipmentResult { TrackingNumber = $"TRK-{taskId}", PickedUp = pickedUp }),
	};
}
