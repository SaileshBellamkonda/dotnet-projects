// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Web.WorkflowDemo.Orders;
using GoldBull.Web.WorkflowDemo.Platform;
using GoldBull.Web.WorkflowDemo.Support;
using GoldBull.Workflow.Schedules;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Starts a few instances and creates one schedule when the demo starts, so that the screens show running, waiting,
/// failed and completed instances and a schedule without any action. Each has a fixed id and is made only when there is
/// none with it, so a database that was used before gets nothing twice.
/// </summary>
/// <param name="orders">The client of the orders hub.</param>
/// <param name="support">The client of the support hub.</param>
/// <param name="platform">The client of the platform hub.</param>
/// <param name="schedules">The schedule client of the platform hub.</param>
/// <param name="logger">Where it says what it started.</param>
internal sealed class DemoSeeder(
	[FromKeyedServices(DemoHubs.ORDERS)] IWorkflowClient orders,
	[FromKeyedServices(DemoHubs.SUPPORT)] IWorkflowClient support,
	[FromKeyedServices(DemoHubs.PLATFORM)] IWorkflowClient platform,
	[FromKeyedServices(DemoHubs.PLATFORM)] IWorkflowScheduleClient schedules,
	ILogger<DemoSeeder> logger) : IHostedService
{
	/// <summary>An order whose two parcels wait for the carrier.</summary>
	public const string WAITING_ORDER = "demo-order-waiting";

	/// <summary>An order that cannot be shipped, and so is refunded.</summary>
	public const string CANCELLED_ORDER = "demo-order-fail";

	/// <summary>A return that waits for an approval.</summary>
	public const string RETURN_TO_APPROVE = "demo-return-approval";

	/// <summary>A ticket that waits to be taken, and is escalated after two minutes.</summary>
	public const string OPEN_TICKET = "demo-ticket-open";

	/// <summary>An onboarded customer.</summary>
	public const string ONBOARDED_CUSTOMER = "demo-onboarding";

	/// <summary>The reconciliation that runs night after night.</summary>
	public const string RECONCILIATION = "demo-reconciliation";

	/// <summary>An import that failed, to rewind.</summary>
	public const string FAILED_IMPORT = "demo-import";

	/// <summary>A schedule that reconciles one night, once a day.</summary>
	public const string RECONCILIATION_SCHEDULE = "demo-reconciliation-daily";

	// Long enough that what waits still does when somebody comes back to it.
	private const int ONE_WEEK_SECONDS = 7 * 24 * 60 * 60;

	/// <inheritdoc/>
	public async Task StartAsync(CancellationToken cancellationToken)
	{
		await SeedAsync(orders, WAITING_ORDER, OrderFulfilmentWorkflow.NAME,
			new OrderInput { OrderId = WAITING_ORDER, Lines = [new("book", 1), new("pen", 2)], PickupTimeoutSeconds = ONE_WEEK_SECONDS },
			Keyed(OrdersHubRegistration.TENANT_A),
			cancellationToken).ConfigureAwait(false);
		await SeedAsync(orders, CANCELLED_ORDER, OrderFulfilmentWorkflow.NAME,
			new OrderInput { OrderId = CANCELLED_ORDER },
			Keyed(OrdersHubRegistration.TENANT_B),
			cancellationToken).ConfigureAwait(false);
		await SeedAsync(orders, RETURN_TO_APPROVE, ReturnAndRefundWorkflow.NAME,
			new ReturnInput { OrderId = "demo-order-returned", Amount = 250, ApprovalTimeoutSeconds = ONE_WEEK_SECONDS, ParcelTimeoutSeconds = ONE_WEEK_SECONDS },
			cancellationToken: cancellationToken).ConfigureAwait(false);

		await SeedAsync(support, OPEN_TICKET, TicketEscalationWorkflow.NAME,
			new TicketInput { TicketId = OPEN_TICKET },
			Tagged("priority", "high"),
			cancellationToken).ConfigureAwait(false);
		await SeedAsync(support, ONBOARDED_CUSTOMER, OnboardCustomerWorkflow.NAME,
			new CustomerInput { Name = "Ada", Email = "ada@example.com", Plan = CustomerPlan.Pro },
			Tagged("region", "eu"),
			cancellationToken).ConfigureAwait(false);

		await SeedAsync(platform, RECONCILIATION, NightlyReconciliationWorkflow.NAME,
			new ReconciliationInput(),
			cancellationToken: cancellationToken).ConfigureAwait(false);
		await SeedAsync(platform, FAILED_IMPORT, PoisonedImportWorkflow.NAME,
			new ImportInput { BatchId = "demo-batch" },
			cancellationToken: cancellationToken).ConfigureAwait(false);

		await SeedScheduleAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	// An interval, so that the first run is a day after the schedule is made and no start of the demo sets one off.
	private async Task SeedScheduleAsync(CancellationToken cancellationToken)
	{
		if (await schedules.GetScheduleAsync(RECONCILIATION_SCHEDULE, cancellationToken).ConfigureAwait(false) is not null)
		{
			return;
		}

		await schedules.CreateScheduleAsync(
			new WorkflowScheduleDefinition
			{
				Id = RECONCILIATION_SCHEDULE,
				WorkflowName = NightlyReconciliationWorkflow.NAME,
				WorkflowVersion = "V1",
				// One night and done: an instance that ran night after night would block the next start.
				Input = JsonPayloadSerializer.Default.Serialize(new ReconciliationInput { Nights = 1, IntervalSeconds = 1 }),
				Interval = TimeSpan.FromDays(1),
				Note = "Reconciles yesterday's orders with the payments.",
			},
			cancellationToken: cancellationToken).ConfigureAwait(false);
		DemoLog.Scheduled(logger, RECONCILIATION_SCHEDULE, NightlyReconciliationWorkflow.NAME);
	}

	private static StartWorkflowOptions Keyed(string fairnessKey) => new() { FairnessKey = fairnessKey };

	private static StartWorkflowOptions Tagged(string name, string value) => new() { Tags = new Dictionary<string, string> { [name] = value } };

	private async Task SeedAsync(IWorkflowClient client, string instanceId, string name, object input, StartWorkflowOptions? options = null, CancellationToken cancellationToken = default)
	{
		if (await client.GetStateAsync(instanceId, cancellationToken: cancellationToken).ConfigureAwait(false) is not null)
		{
			return;
		}

		await client.StartWorkflowAsync(instanceId, name, "V1", input, options, cancellationToken).ConfigureAwait(false);
		DemoLog.Seeded(logger, instanceId, name);
	}
}
