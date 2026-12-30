// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>A running <see cref="ServiceBusProcessor"/>.</summary>
/// <remarks>
/// The processor reconnects by itself. A failure that no new attempt can get over ends the subscription, so that the consumer opens a new one
/// and reads the settings of the connection again.
/// </remarks>
internal sealed class ServiceBusClientSubscription : IServiceBusSubscription
{
	private readonly ServiceBusProcessor _processor;
	private readonly TaskCompletionSource<Exception> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private ServiceBusClientSubscription(ServiceBusProcessor processor) => _processor = processor;

	/// <inheritdoc/>
	public Task<Exception> Closed => _closed.Task;

	/// <summary>Starts a processor, which the subscription owns.</summary>
	/// <param name="processor">The processor, not yet started.</param>
	/// <param name="handle">Handles a message.</param>
	/// <param name="report">Is told about failures that the processor gets over.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the subscription.</returns>
	public static async Task<IServiceBusSubscription> StartAsync(
		ServiceBusProcessor processor, Func<ServiceBusDelivery, Task> handle, Func<Exception, Task> report, CancellationToken cancellationToken)
	{
		ServiceBusClientSubscription subscription = new(processor);
		processor.ProcessMessageAsync += arguments => handle(Delivery(arguments));
		processor.ProcessErrorAsync += arguments =>
		{
			if (IsFinal(arguments.Exception))
			{
				_ = subscription._closed.TrySetResult(arguments.Exception);
				return Task.CompletedTask;
			}

			return report(arguments.Exception);
		};

		try
		{
			await processor.StartProcessingAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await processor.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return subscription;
	}

	/// <inheritdoc/>
	// Stops the processor, which waits until the handlers have returned
	public ValueTask DisposeAsync() => _processor.DisposeAsync();

	private static ServiceBusDelivery Delivery(ProcessMessageEventArgs arguments) => new()
	{
		Message = ServiceBusDelivery.Read(arguments.Message),
		CompleteAsync = cancellationToken => arguments.CompleteMessageAsync(arguments.Message, cancellationToken),
		DeadLetterAsync = (reason, cancellationToken)
			=> arguments.DeadLetterMessageAsync(arguments.Message, reason, deadLetterErrorDescription: null, cancellationToken),
	};

	private static bool IsFinal(Exception exception) => exception is UnauthorizedAccessException or InvalidOperationException
		or ServiceBusException { Reason: ServiceBusFailureReason.MessagingEntityNotFound or ServiceBusFailureReason.MessagingEntityDisabled };
}
