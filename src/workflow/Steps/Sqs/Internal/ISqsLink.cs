// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>A client of one connection, which the steps, the consumers and the tester call.</summary>
internal interface ISqsLink : IDisposable
{
	/// <summary>Sends the message of a request.</summary>
	/// <param name="request">The queue and the message.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the ids of the sent message.</returns>
	Task<SqsSendResultV1> SendAsync(SqsSendRequestV1 request, CancellationToken cancellationToken);

	/// <summary>Gets the address of a queue, which the other calls of a queue take.</summary>
	/// <param name="queue">The name of the queue.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the address, at the address of the connection.</returns>
	Task<string> GetQueueUrlAsync(string queue, CancellationToken cancellationToken);

	/// <summary>Waits up to 20 seconds for messages of a queue.</summary>
	/// <param name="queueUrl">The address of the queue.</param>
	/// <param name="count">The most messages to take, from 1 to 10.</param>
	/// <param name="visibility">How long the messages stay invisible to other receivers.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the messages, none when the queue stayed empty.</returns>
	Task<IReadOnlyList<SqsDelivery>> ReceiveAsync(string queueUrl, int count, TimeSpan visibility, CancellationToken cancellationToken);

	/// <summary>Keeps a received message invisible for a further time, counted from now.</summary>
	/// <param name="queueUrl">The address of the queue.</param>
	/// <param name="receiptHandle">The handle of the receive.</param>
	/// <param name="visibility">How long the message stays invisible.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service took the change.</returns>
	Task ChangeVisibilityAsync(string queueUrl, string receiptHandle, TimeSpan visibility, CancellationToken cancellationToken);

	/// <summary>Removes a received message from its queue.</summary>
	/// <param name="queueUrl">The address of the queue.</param>
	/// <param name="receiptHandle">The handle of the receive.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service removed the message.</returns>
	Task DeleteAsync(string queueUrl, string receiptHandle, CancellationToken cancellationToken);

	/// <summary>Sends a received message to a dead letter queue, with the reason it was rejected.</summary>
	/// <param name="queueUrl">The address of the dead letter queue.</param>
	/// <param name="delivery">The received message, which is sent with its body and attributes.</param>
	/// <param name="reason">The reason code.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service returned a message id.</returns>
	Task DeadLetterAsync(string queueUrl, SqsDelivery delivery, string reason, CancellationToken cancellationToken);

	/// <summary>Asks the service whether it accepts the connection, without sending a message.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that completes when the service answered.</returns>
	Task ProbeAsync(CancellationToken cancellationToken);
}
