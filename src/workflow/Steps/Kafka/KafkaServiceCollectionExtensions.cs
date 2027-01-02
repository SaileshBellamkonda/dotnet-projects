// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.Workflow.Steps.Kafka.Internal;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>Extension methods that register the Kafka consumers.</summary>
public static class KafkaServiceCollectionExtensions
{
	/// <summary>Registers a hosted service that turns the records of a topic into workflow starts or events.</summary>
	/// <param name="services">The services.</param>
	/// <param name="name">The name of the subscription, which names its options and is part of the instance ids; it holds no <c>:</c>.</param>
	/// <param name="configure">Sets the connection, the topic, the group and the trigger. It runs more than once, so it only sets options.</param>
	/// <returns>The <paramref name="services"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or the options name no connection, topic or group, or name the source topic as
	/// the dead letter topic, or the trigger options cannot be used.
	/// </exception>
	/// <remarks>
	/// The host registers the connection services with <c>AddConnections</c> and a workflow client. The consumer asks the connection for the step
	/// name <c>Kafka/Consume</c>. A connection without TLS needs <see cref="KafkaStepOptions.AllowPlaintext"/> on the unkeyed options.
	/// </remarks>
	public static IServiceCollection AddKafkaWorkflowConsumer(this IServiceCollection services, string name, Action<KafkaConsumerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(configure);

		_ = services.AddOptions<KafkaConsumerOptions>(name)
			.Configure(configure)
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Connection), "KafkaConsumerOptions.Connection must name a connection.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Topic), "KafkaConsumerOptions.Topic must name a topic.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.GroupId), "KafkaConsumerOptions.GroupId must name a consumer group.")
			.Validate(
				static options => !string.Equals(options.DeadLetterTopic, options.Topic, StringComparison.Ordinal),
				"KafkaConsumerOptions.DeadLetterTopic must differ from Topic.")
			.ValidateOnStart();

		_ = services.AddWorkflowTrigger(name, trigger => configure(new KafkaConsumerOptions(trigger)));

		KafkaRegistration.AddShared(services, name, KafkaRegistration.STEP_PREFIX);
		_ = services.AddSingleton<IHostedService>(provider => new KafkaConsumer(
			name,
			provider.GetRequiredService<IOptionsMonitor<KafkaConsumerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<KafkaStepOptions>>(),
			provider.GetRequiredService<IWorkflowTriggerProcessor>(),
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<KafkaConnector>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<KafkaConsumer>>(),
			provider.GetService<IMeterFactory>()));

		return services;
	}
}
