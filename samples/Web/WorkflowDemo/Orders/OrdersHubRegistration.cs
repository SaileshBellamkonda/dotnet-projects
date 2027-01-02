// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>What the worker of the orders hub runs, and what its steps are made of.</summary>
internal static class OrdersHubRegistration
{
	/// <summary>The limit every charge and refund runs under, as a payment provider that takes few requests at once.</summary>
	public const string PAYMENTS_LIMIT = "payments";

	/// <summary>The fairness key of the tenant with the larger share.</summary>
	public const string TENANT_A = "tenant-a";

	/// <summary>The fairness key of the tenant with the smaller share.</summary>
	public const string TENANT_B = "tenant-b";

	/// <summary>Registers the fake services the steps call.</summary>
	/// <param name="services">Where to register them.</param>
	/// <returns><paramref name="services"/>.</returns>
	public static IServiceCollection AddOrderSteps(this IServiceCollection services) => services
		.AddSingleton<IInventorySteps, InventorySteps>()
		.AddSingleton<IPaymentSteps, PaymentSteps>()
		.AddSingleton<IShippingSteps, ShippingSteps>()
		.AddSingleton<INotificationSteps, NotificationSteps>();

	/// <summary>Registers the workflows and steps of the hub.</summary>
	/// <param name="worker">The hub's worker.</param>
	public static void Register(IWorkflowWorkerBuilder worker)
	{
		ArgumentNullException.ThrowIfNull(worker);

		worker
			.AddAnnotatedWorkflowsFrom(typeof(OrderFulfilmentWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(ShipmentWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(ReturnAndRefundWorkflow))
			.AddEntity(static _ => new InventoryEntity(), InventoryEntity.NAME)
			// Lets the screens call an operation of an entity and show what it answers.
			.AddEntityCallWorkflow()
			.AddAnnotatedStepsFromInterface<IInventorySteps>()
			.AddAnnotatedStepsFromInterface<IPaymentSteps>()
			.AddAnnotatedStepsFromInterface<IShippingSteps>()
			.AddAnnotatedStepsFromInterface<INotificationSteps>()
			.AddWorkflowLimit(new WorkflowLimitDefinition { Name = PAYMENTS_LIMIT, MaxConcurrent = 2 })
			// Tenant A gets three step starts for every one of tenant B while both have steps waiting.
			.AddWorkflowFairness(
				new WorkflowFairnessSettings { Enabled = true },
				new WorkflowFairnessKey { Key = TENANT_A, Weight = 3 },
				new WorkflowFairnessKey { Key = TENANT_B, Weight = 1 });
	}
}
