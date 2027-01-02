// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>Registers workflow trigger subscriptions.</summary>
public static class WorkflowTriggerServiceCollectionExtensions
{
	/// <summary>Registers one subscription, and the dispatcher and processor that all subscriptions share.</summary>
	/// <param name="services">The service collection to configure.</param>
	/// <param name="name">The name of the subscription. It is part of every instance id the subscription derives.</param>
	/// <param name="configure">Configures the options of the subscription.</param>
	/// <returns><paramref name="services"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/>, <paramref name="name"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	/// <remarks>
	/// The options are checked when the host starts. The host registers the workflow store and, under
	/// <see cref="WorkflowTriggerOptions.ClientServiceKey"/>, the workflow client with <c>AddWorkflowClient</c>.
	/// </remarks>
	public static IServiceCollection AddWorkflowTrigger(this IServiceCollection services, string name, Action<WorkflowTriggerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(configure);

		_ = services.AddOptions<WorkflowTriggerOptions>(name)
			.Configure(configure)
			.ValidateOnStart();

		_ = services.AddLogging();
		_ = services.AddJmesPath();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<WorkflowTriggerOptions>, WorkflowTriggerOptionsValidator>());
		services.TryAddSingleton<WorkflowTriggerMessageParser>();
		services.TryAddSingleton<WorkflowTriggerStartAction>();
		services.TryAddSingleton<WorkflowTriggerRaiseAction>();
		services.TryAddSingleton<WorkflowTriggerMetrics>();
		services.TryAddSingleton<IWorkflowTriggerDispatcher, WorkflowTriggerDispatcher>();
		services.TryAddSingleton<IWorkflowTriggerProcessor, WorkflowTriggerProcessor>();

		return services;
	}
}
