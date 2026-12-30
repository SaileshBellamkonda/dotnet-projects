// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>An open client of one Service Bus, which the tests replace.</summary>
internal interface IServiceBusLink : IAsyncDisposable
{
	/// <summary>Gets whether the link can still be used.</summary>
	bool IsOpen { get; }

	/// <summary>Sends a message and waits until the service has accepted it.</summary>
	/// <param name="request">The destination and the message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service has accepted the message.</returns>
	Task SendAsync(ServiceBusSendRequestV1 request, CancellationToken cancellationToken);

	/// <summary>Asks the service whether it can be reached and takes the sign-in, without sending a message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service has answered.</returns>
	Task ProbeAsync(CancellationToken cancellationToken);

	/// <summary>Asks the service whether a queue or subscription can be read without sessions, without taking a message.</summary>
	/// <param name="source">The queue or subscription.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the source can be read.</returns>
	/// <exception cref="ServiceBusSessionRequiredException">The source requires sessions.</exception>
	Task CheckSourceAsync(ServiceBusSource source, CancellationToken cancellationToken);

	/// <summary>Starts to receive from a queue or subscription. Each message is locked until it is settled, and nothing is fetched ahead.</summary>
	/// <param name="source">The queue or subscription.</param>
	/// <param name="maxConcurrentCalls">How many messages are handled at once.</param>
	/// <param name="maxLockRenewal">How long the lock of a message that is being handled is renewed.</param>
	/// <param name="handle">Handles a message. A message that it does not settle comes again when its lock expires.</param>
	/// <param name="report">Is told about failures that the receive gets over, a lost lock among them.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running receive.</returns>
	Task<IServiceBusSubscription> SubscribeAsync(
		ServiceBusSource source, int maxConcurrentCalls, TimeSpan maxLockRenewal, Func<ServiceBusDelivery, Task> handle,
		Func<Exception, Task> report, CancellationToken cancellationToken);
}
