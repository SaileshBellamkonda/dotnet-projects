// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.ServiceBus.Internal;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>Extension methods that register the Service Bus steps in Workflow.</summary>
public static class WorkflowStepsServiceBusWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IServiceBusSteps"/>, its steps and the tester of the connection type <c>servicebus</c>.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="ServiceBusStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for
	/// the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. No consumer is started: see
	/// <see cref="ServiceBusServiceCollectionExtensions.AddServiceBusWorkflowConsumer"/>.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddServiceBusSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<ServiceBusStepOptions>(optionsName).ValidateOnStart();

		ServiceBusRegistration.AddShared(
			builder.Services, optionsName, key is null ? ServiceBusRegistration.STEP_PREFIX : $"{key}/{ServiceBusRegistration.STEP_PREFIX}");
		builder.Services.TryAddKeyedTransient<IServiceBusSteps>(key, (provider, _) => new ServiceBusSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<ServiceBusConnector>(),
			provider.GetRequiredService<IOptionsMonitor<ServiceBusStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<ServiceBusSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IServiceBusSteps>(serviceKey);
	}
}
