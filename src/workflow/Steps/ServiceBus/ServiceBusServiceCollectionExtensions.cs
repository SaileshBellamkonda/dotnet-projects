// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.ServiceBus.Internal;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>Extension methods that register the Service Bus consumers.</summary>
public static class ServiceBusServiceCollectionExtensions
{
	/// <summary>Registers a hosted service that turns the messages of a queue or subscription into workflow starts or events.</summary>
	/// <param name="services">The services.</param>
	/// <param name="name">The name of the subscription, which names its options and is part of the instance ids; it holds no <c>:</c>.</param>
	/// <param name="configure">
	/// Sets the connection, the queue or the topic with its subscription, and the trigger. It runs more than once, so it only sets options.
	/// </param>
	/// <returns>The <paramref name="services"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or the options name no connection, or not exactly one source, or the trigger
	/// options cannot be used.
	/// </exception>
	/// <exception cref="InvalidOperationException">Thrown when the host starts and the queue or subscription requires sessions.</exception>
	/// <remarks>
	/// The host registers the connection services with <c>AddConnections</c> and a workflow client. The consumer asks the connection for the step
	/// name <c>ServiceBus/Consume</c>. A connection without TLS needs <see cref="ServiceBusStepOptions.AllowPlaintext"/> on the unkeyed options.
	/// </remarks>
	public static IServiceCollection AddServiceBusWorkflowConsumer(this IServiceCollection services, string name, Action<ServiceBusConsumerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(configure);

		_ = services.AddOptions<ServiceBusConsumerOptions>(name)
			.Configure(configure)
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Connection), "ServiceBusConsumerOptions.Connection must name a connection.")
			.Validate(
				static options => string.IsNullOrWhiteSpace(options.Queue)
					? !string.IsNullOrWhiteSpace(options.Topic) && !string.IsNullOrWhiteSpace(options.Subscription)
					: string.IsNullOrWhiteSpace(options.Topic) && string.IsNullOrWhiteSpace(options.Subscription),
				"ServiceBusConsumerOptions needs either Queue, or Topic and Subscription.")
			.Validate(static options => options.MaxLockRenewalDuration > TimeSpan.Zero, "ServiceBusConsumerOptions.MaxLockRenewalDuration must be greater than zero.")
			.ValidateOnStart();

		_ = services.AddWorkflowTrigger(name, trigger => configure(new ServiceBusConsumerOptions(trigger)));

		ServiceBusRegistration.AddShared(services, name, ServiceBusRegistration.STEP_PREFIX);
		_ = services.AddSingleton<IHostedService>(provider => new ServiceBusConsumer(
			name,
			provider.GetRequiredService<IOptionsMonitor<ServiceBusConsumerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<ServiceBusStepOptions>>(),
			provider.GetRequiredService<IWorkflowTriggerProcessor>(),
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<ServiceBusConnector>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<ServiceBusConsumer>>()));

		return services;
	}
}
