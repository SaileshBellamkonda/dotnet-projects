// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Platform;

/// <summary>What the worker of the platform hub runs, and what its steps are made of.</summary>
internal static class PlatformHubRegistration
{
	/// <summary>Registers the fake services the steps call.</summary>
	/// <param name="services">Where to register them.</param>
	/// <returns><paramref name="services"/>.</returns>
	public static IServiceCollection AddPlatformSteps(this IServiceCollection services) => services
		.AddSingleton<IReconciliationSteps, ReconciliationSteps>();

	/// <summary>Registers the workflows and steps of the hub.</summary>
	/// <param name="worker">The hub's worker.</param>
	public static void Register(IWorkflowWorkerBuilder worker)
	{
		ArgumentNullException.ThrowIfNull(worker);

		worker
			.AddAnnotatedWorkflowsFrom(typeof(NightlyReconciliationWorkflow))
			.AddAnnotatedWorkflowsFrom(typeof(PoisonedImportWorkflow))
			.AddAnnotatedStepsFromInterface<IReconciliationSteps>();
	}
}
