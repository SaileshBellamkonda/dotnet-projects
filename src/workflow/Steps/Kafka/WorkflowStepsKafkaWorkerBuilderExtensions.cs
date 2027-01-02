// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Kafka.Internal;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>Extension methods that register the Kafka steps in Workflow.</summary>
public static class WorkflowStepsKafkaWorkerBuilderExtensions
{
	/// <summary>Registers <see cref="IKafkaSteps"/>, its steps and the tester of the connection type <c>kafka</c>.</summary>
	/// <param name="builder">The <see cref="IWorkflowWorkerBuilder"/> to configure.</param>
	/// <param name="serviceKey">
	/// The service key, which also names the <see cref="KafkaStepOptions"/> and prefixes the step names; <see langword="null"/> or blank for the
	/// unkeyed registration.
	/// </param>
	/// <returns>The <see cref="IWorkflowWorkerBuilder"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <exception cref="OptionsValidationException">Thrown when the host starts without the connection services.</exception>
	/// <remarks>
	/// The host registers the connection services, before or after this call, with <c>AddConnections</c>. No consumer is started: see
	/// <see cref="KafkaServiceCollectionExtensions.AddKafkaWorkflowConsumer"/>.
	/// </remarks>
	public static IWorkflowWorkerBuilder AddKafkaSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(builder);

		string? key = string.IsNullOrWhiteSpace(serviceKey) ? null : serviceKey;
		string optionsName = key ?? Options.DefaultName;

		_ = builder.Services.AddOptions<KafkaStepOptions>(optionsName).ValidateOnStart();

		KafkaRegistration.AddShared(
			builder.Services, optionsName, key is null ? KafkaRegistration.STEP_PREFIX : $"{key}/{KafkaRegistration.STEP_PREFIX}");
		builder.Services.TryAddKeyedTransient<IKafkaSteps>(key, (provider, _) => new KafkaSteps(
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<KafkaConnector>(),
			provider.GetRequiredService<IOptionsMonitor<KafkaStepOptions>>().Get(optionsName),
			provider.GetService<ILogger<KafkaSteps>>(),
			provider.GetService<IMeterFactory>()));

		return builder.AddAnnotatedStepsFromInterface<IKafkaSteps>(serviceKey);
	}
}
