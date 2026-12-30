// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>A locked message and how it is settled.</summary>
/// <remarks>Not a record: the text of a record would hold the headers.</remarks>
internal sealed class ServiceBusDelivery
{
	/// <summary>Gets what the trigger processor is given.</summary>
	public required WorkflowTriggerMessage Message { get; init; }

	/// <summary>Gets what removes the message from its source.</summary>
	public required Func<CancellationToken, Task> CompleteAsync { get; init; }

	/// <summary>Gets what moves the message to the dead letter queue of its source, with a reason code.</summary>
	public required Func<string, CancellationToken, Task> DeadLetterAsync { get; init; }

	/// <summary>Reads a received message.</summary>
	/// <param name="received">The message.</param>
	/// <returns>What the trigger processor is given.</returns>
	public static WorkflowTriggerMessage Read(ServiceBusReceivedMessage received)
	{
		ArgumentNullException.ThrowIfNull(received);

		Dictionary<string, string> headers = new(StringComparer.Ordinal);
		foreach ((string key, object value) in received.ApplicationProperties)
		{
			if (value is not null && Convert.ToString(value, CultureInfo.InvariantCulture) is { } text)
			{
				headers[key] = text;
			}
		}

		return new WorkflowTriggerMessage(
			string.IsNullOrEmpty(received.MessageId) ? null : received.MessageId,
			received.Subject,
			received.ContentType,
			received.Body.ToMemory(),
			headers,
			received.EnqueuedTime == default ? null : received.EnqueuedTime);
	}
}
