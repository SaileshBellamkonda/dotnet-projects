// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.RabbitMq.Internal;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>Extension methods that register the RabbitMq steps in Workflow.</summary>
public static class WorkflowStepsRabbitMqWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IRabbitMqSteps"/>, its steps and the tester of the connection type <c>rabbitmq</c>.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="RabbitMqStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for
	/// the unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. No consumer is started: see
	/// <see cref="RabbitMqServiceCollectionExtensions.AddRabbitMqWorkflowConsumer"/>.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddRabbitMqSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<RabbitMqStepOptions>(optionsName).ValidateOnStart();

		RabbitMqRegistration.AddShared(
			builder.Services, optionsName, key is null ? RabbitMqRegistration.STEP_PREFIX : $"{key}/{RabbitMqRegistration.STEP_PREFIX}");
		builder.Services.TryAddKeyedTransient<IRabbitMqSteps>(key, (provider, _) => new RabbitMqSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<RabbitMqConnector>(),
			provider.GetRequiredService<IOptionsMonitor<RabbitMqStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<RabbitMqSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IRabbitMqSteps>(serviceKey);
	}
}
