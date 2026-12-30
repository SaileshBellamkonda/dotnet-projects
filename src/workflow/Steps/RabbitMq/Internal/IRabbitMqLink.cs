// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>An open connection to a broker, as the publish step and the consumers use it.</summary>
/// <remarks>The seam of the client library: a test stands in a link that answers what a real broker cannot be made to answer.</remarks>
internal interface IRabbitMqLink : IAsyncDisposable
{
	/// <summary>Gets whether the connection can still be used.</summary>
	bool IsOpen { get; }

	/// <summary>Publishes a message as mandatory and waits for the confirmation of the broker.</summary>
	/// <param name="request">The destination and the message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the broker confirmed and routed the message.</returns>
	Task PublishAsync(RabbitMqPublishRequestV1 request, CancellationToken cancellationToken);

	/// <summary>Consumes a queue with manual acknowledgement.</summary>
	/// <param name="queue">The queue, which has to exist.</param>
	/// <param name="prefetch">The most deliveries that are unsettled, and handled, at once.</param>
	/// <param name="handle">Handles a delivery and settles it through the subscription; it does not throw.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the subscription.</returns>
	Task<IRabbitMqSubscription> SubscribeAsync(
		string queue, ushort prefetch, Func<IRabbitMqSubscription, RabbitMqDelivery, Task> handle, CancellationToken cancellationToken);

	/// <summary>Publishes a delivery to a dead letter queue as mandatory and waits for the confirmation of the broker.</summary>
	/// <param name="queue">The dead letter queue.</param>
	/// <param name="delivery">The delivery.</param>
	/// <param name="reason">The reason code, sent as a header.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the broker confirmed and routed the message.</returns>
	Task DeadLetterAsync(string queue, RabbitMqDelivery delivery, string reason, CancellationToken cancellationToken);
}
