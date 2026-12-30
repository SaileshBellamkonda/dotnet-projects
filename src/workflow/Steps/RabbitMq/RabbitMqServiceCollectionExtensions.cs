// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.RabbitMq.Internal;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>Extension methods that register the RabbitMQ consumers.</summary>
public static class RabbitMqServiceCollectionExtensions
{
	/// <summary>Registers a hosted service that turns the messages of a queue into workflow starts or events.</summary>
	/// <param name="services">The services.</param>
	/// <param name="name">The name of the subscription, which names its options and is part of the instance ids; it holds no <c>:</c>.</param>
	/// <param name="configure">
	/// Sets the connection, the queue, the dead letter handling and the trigger. It runs more than once, so it only sets options.
	/// </param>
	/// <returns>The <paramref name="services"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or the options name no connection or no queue, or not exactly one way to dead
	/// letter, or the trigger options cannot be used.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The host registers the connection services with <c>AddConnections</c> and a workflow client. The consumer asks the connection for the step
	/// name <c>RabbitMq/Consume</c>. A connection without TLS needs <see cref="RabbitMqStepOptions.AllowPlaintext"/> on the unkeyed options.
	/// </para>
	/// <para>
	/// The consumer declares no queue and no exchange. A broker that cannot be used is tried again and does not stop the host.
	/// </para>
	/// </remarks>
	public static IServiceCollection AddRabbitMqWorkflowConsumer(this IServiceCollection services, string name, Action<RabbitMqConsumerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(configure);

		_ = services.AddOptions<RabbitMqConsumerOptions>(name)
			.Configure(configure)
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Connection), "RabbitMqConsumerOptions.Connection must name a connection.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Queue), "RabbitMqConsumerOptions.Queue must name a queue.")
			.Validate(
				static options => string.IsNullOrWhiteSpace(options.DeadLetterQueue) == options.UseBrokerDeadLettering,
				"RabbitMqConsumerOptions needs exactly one of DeadLetterQueue and UseBrokerDeadLettering.")
			.Validate(
				static options => !string.Equals(options.DeadLetterQueue, options.Queue, StringComparison.Ordinal),
				"RabbitMqConsumerOptions.DeadLetterQueue must not be the consumed queue.")
			.ValidateOnStart();

		_ = services.AddWorkflowTrigger(name, trigger => configure(new RabbitMqConsumerOptions(trigger)));

		RabbitMqRegistration.AddShared(services, name, RabbitMqRegistration.STEP_PREFIX);
		_ = services.AddSingleton<IHostedService>(provider => new RabbitMqConsumer(
			name,
			provider.GetRequiredService<IOptionsMonitor<RabbitMqConsumerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<RabbitMqStepOptions>>(),
			provider.GetRequiredService<IWorkflowTriggerProcessor>(),
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<RabbitMqConnector>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<RabbitMqConsumer>>()));

		return services;
	}
}
