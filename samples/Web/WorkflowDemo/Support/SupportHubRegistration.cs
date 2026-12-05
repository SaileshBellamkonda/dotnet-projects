// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Support;

/// <summary>What the worker of the support hub runs, and what its steps are made of.</summary>
internal static class SupportHubRegistration
{
	/// <summary>Registers the fake services the steps call.</summary>
	/// <param name="services">Where to register them.</param>
	/// <returns><paramref name="services"/>.</returns>
	public static IServiceCollection AddSupportSteps(this IServiceCollection services) => services
		.AddSingleton<ISupportSteps, SupportSteps>();

	/// <summary>Registers the workflows and steps of the hub.</summary>
	/// <param name="worker">The hub's worker.</param>
	public static void Register(IWorkflowWorkerBuilder worker)
	{
		ArgumentNullException.ThrowIfNull(worker);

		worker
			.AddAnnotatedWorkflowsFrom(typeof(TicketEscalationWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(OnboardCustomerWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(WelcomeCustomerWorkflow))
			.AddAnnotatedStepsFromInterface<ISupportSteps>()
			.DescribeDefinition(new WorkflowDefinitionDescriptor
			{
				Kind = WorkflowDefinitionKind.Workflow,
				Name = OnboardCustomerWorkflow.NAME,
				Version = "V1",
				InputSchema = OnboardCustomerWorkflow.INPUT_SCHEMA,
			});
	}
}
