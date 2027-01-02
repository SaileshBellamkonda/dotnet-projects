// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Sqs.Internal;

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>Extension methods that register the SQS consumers.</summary>
public static class SqsServiceCollectionExtensions
{
	/// <summary>Registers a hosted service that turns the messages of a queue into workflow starts or events.</summary>
	/// <param name="services">The services.</param>
	/// <param name="name">The name of the subscription, which names its options and is part of the instance ids; it holds no <c>:</c>.</param>
	/// <param name="configure">Sets the connection, the queue, the dead letter queue and the trigger. It runs more than once, so it only sets options.</param>
	/// <returns>The <paramref name="services"/> for method chaining.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="name"/> is <see langword="null"/>, empty or white space.</exception>
	/// <exception cref="OptionsValidationException">
	/// Thrown when the host starts without the connection services, or the options name no connection, queue or dead letter queue, or name the
	/// source queue as the dead letter queue, or the trigger options cannot be used.
	/// </exception>
	/// <remarks>
	/// The host registers the connection services with <c>AddConnections</c> and a workflow client. The consumer asks the connection for the step
	/// name <c>Sqs/Consume</c>. A connection without TLS needs <see cref="SqsStepOptions.AllowPlaintext"/> on the unkeyed options.
	/// </remarks>
	public static IServiceCollection AddSqsWorkflowConsumer(this IServiceCollection services, string name, Action<SqsConsumerOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(configure);

		_ = services.AddOptions<SqsConsumerOptions>(name)
			.Configure(configure)
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Connection), "SqsConsumerOptions.Connection must name a connection.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.Queue), "SqsConsumerOptions.Queue must name a queue.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.DeadLetterQueue), "SqsConsumerOptions.DeadLetterQueue must name a queue.")
			.Validate(
				static options => !string.Equals(options.DeadLetterQueue, options.Queue, StringComparison.Ordinal),
				"SqsConsumerOptions.DeadLetterQueue must differ from Queue.")
			// The same rule as for a send: a queue is named, never addressed
			.Validate(static options => SqsQueueNames.IsName(options.Queue ?? ""), "SqsConsumerOptions.Queue must be the name of a queue.")
			.Validate(
				static options => SqsQueueNames.IsName(options.DeadLetterQueue ?? ""),
				"SqsConsumerOptions.DeadLetterQueue must be the name of a queue.")
			// A FIFO queue needs the group of a message, which a standard queue does not give
			.Validate(
				static options => options.Queue?.EndsWith(SqsQueueNames.FIFO_SUFFIX, StringComparison.Ordinal)
					== options.DeadLetterQueue?.EndsWith(SqsQueueNames.FIFO_SUFFIX, StringComparison.Ordinal),
				"SqsConsumerOptions.DeadLetterQueue must be a FIFO queue exactly when Queue is one.")
			.Validate(
				static options => options.VisibilityTimeout >= TimeSpan.FromSeconds(2) && options.VisibilityTimeout <= TimeSpan.FromHours(12),
				"SqsConsumerOptions.VisibilityTimeout is from 2 seconds to 12 hours.")
			.ValidateOnStart();

		_ = services.AddWorkflowTrigger(name, trigger => configure(new SqsConsumerOptions(trigger)));

		SqsRegistration.AddShared(services, name, SqsRegistration.STEP_PREFIX);
		_ = services.AddSingleton<IHostedService>(provider => new SqsConsumer(
			name,
			provider.GetRequiredService<IOptionsMonitor<SqsConsumerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>(),
			provider.GetRequiredService<IOptionsMonitor<SqsStepOptions>>(),
			provider.GetRequiredService<IWorkflowTriggerProcessor>(),
			provider.GetRequiredService<IConnectionSource>(),
			provider.GetRequiredService<IConnectionRedactor>(),
			provider.GetRequiredService<SqsConnector>(),
			provider.GetService<TimeProvider>() ?? TimeProvider.System,
			provider.GetService<ILogger<SqsConsumer>>()));

		return services;
	}
}
