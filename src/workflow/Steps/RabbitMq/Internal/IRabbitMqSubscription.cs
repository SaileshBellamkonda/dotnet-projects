// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>The consumption of one queue, through which its deliveries are settled. Disposing it gives back what is unsettled.</summary>
internal interface IRabbitMqSubscription : IAsyncDisposable
{
	/// <summary>Gets what completes when the broker delivers no more.</summary>
	/// <value>
	/// Completes with what the broker or the client said when the consumer was cancelled, the channel was closed or the connection was lost.
	/// Disposing the subscription does not have to complete it.
	/// </value>
	Task<string> Closed { get; }

	/// <summary>Acknowledges a delivery, which removes it from the queue.</summary>
	/// <param name="deliveryTag">The tag of the delivery.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the acknowledgement is sent.</returns>
	Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken);

	/// <summary>Rejects a delivery without requeue, for the dead letter policy of the broker to take.</summary>
	/// <param name="deliveryTag">The tag of the delivery.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the rejection is sent.</returns>
	Task RejectAsync(ulong deliveryTag, CancellationToken cancellationToken);
}
