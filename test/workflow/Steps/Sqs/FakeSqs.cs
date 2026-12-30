// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;

using GoldBull.Workflow.Steps.Sqs.Internal;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>Stands in for the AWS SDK: records what was opened and sent, and fails when told to.</summary>
internal sealed class FakeSqs
{
	public List<SqsConnectionSettings> Connections { get; } = [];

	public List<SqsSendRequestV1> Sent { get; } = [];

	public int Probes { get; private set; }

	public Exception? ConnectFailure { get; init; }

	public Exception? SendFailure { get; init; }

	public Exception? ProbeFailure { get; init; }

	/// <summary>Gets the message id the service answers with.</summary>
	public string ServiceMessageId { get; init; } = "service-1";

	/// <summary>Gets or sets what the next receives throw, one for each.</summary>
	public ConcurrentQueue<Exception> ReceiveFailures { get; } = new();

	/// <summary>Gets the messages that the queue has yet to give out.</summary>
	public ConcurrentQueue<SqsDelivery> Messages { get; } = new();

	/// <summary>Gets how many messages each receive asked for.</summary>
	public ConcurrentQueue<int> Asked { get; } = new();

	/// <summary>Gets every extension: the handle and the time.</summary>
	public ConcurrentQueue<(string Handle, TimeSpan Visibility)> Extensions { get; } = new();

	/// <summary>Gets the handles of the deleted messages.</summary>
	public ConcurrentQueue<string> Deleted { get; } = new();

	/// <summary>Gets or sets what an extension throws.</summary>
	public Exception? ExtensionFailure { get; set; }

	/// <summary>Gets the dead letters: the queue, the handle of the message and the reason.</summary>
	public ConcurrentQueue<(string QueueUrl, string Handle, string Reason)> DeadLetters { get; } = new();

	/// <summary>Gets how many dead letters were tried.</summary>
	public ConcurrentQueue<string> DeadLetterTries { get; } = new();

	/// <summary>Gets or sets what a dead letter throws.</summary>
	public Exception? DeadLetterFailure { get; set; }

	/// <summary>Puts a message with the handle <c>handle-{id}</c> into the queue.</summary>
	public void Add(string id, string body = "{}") => Messages.Enqueue(new SqsDelivery
	{
		ReceiptHandle = $"handle-{id}",
		ServiceMessageId = id,
		Body = body,
		Attributes = new Dictionary<string, Amazon.SQS.Model.MessageAttributeValue>(),
		Message = new WorkflowTriggerMessage(id, Subject: null, ContentType: null, Encoding.UTF8.GetBytes(body), new Dictionary<string, string>(), SentAt: null),
	});

	public ISqsLink Connect(SqsConnectionSettings settings)
	{
		if (ConnectFailure is not null)
		{
			throw ConnectFailure;
		}

		Connections.Add(settings);
		return new Link(this);
	}

	private sealed class Link(FakeSqs sqs) : ISqsLink
	{
		public Task<SqsSendResultV1> SendAsync(SqsSendRequestV1 request, CancellationToken cancellationToken)
		{
			if (sqs.SendFailure is not null)
			{
				return Task.FromException<SqsSendResultV1>(sqs.SendFailure);
			}

			sqs.Sent.Add(request);
			return Task.FromResult(new SqsSendResultV1(request.Queue, request.MessageId, sqs.ServiceMessageId));
		}

		public Task ProbeAsync(CancellationToken cancellationToken)
		{
			sqs.Probes++;
			return sqs.ProbeFailure is null ? Task.CompletedTask : Task.FromException(sqs.ProbeFailure);
		}

		public Task<string> GetQueueUrlAsync(string queue, CancellationToken cancellationToken) => Task.FromResult($"https://sqs.example.test/{queue}");

		// A long poll: it returns when there is a message, or with none after a short while
		public async Task<IReadOnlyList<SqsDelivery>> ReceiveAsync(
			string queueUrl, int count, TimeSpan visibility, CancellationToken cancellationToken)
		{
			sqs.Asked.Enqueue(count);
			if (sqs.ReceiveFailures.TryDequeue(out Exception? failure))
			{
				throw failure;
			}

			if (sqs.Messages.IsEmpty)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken).ConfigureAwait(false);
			}

			List<SqsDelivery> taken = [];
			while (taken.Count < count && sqs.Messages.TryDequeue(out SqsDelivery? delivery))
			{
				taken.Add(delivery);
			}

			return taken;
		}

		public Task ChangeVisibilityAsync(string queueUrl, string receiptHandle, TimeSpan visibility, CancellationToken cancellationToken)
		{
			sqs.Extensions.Enqueue((receiptHandle, visibility));
			return sqs.ExtensionFailure is null ? Task.CompletedTask : Task.FromException(sqs.ExtensionFailure);
		}

		public Task DeleteAsync(string queueUrl, string receiptHandle, CancellationToken cancellationToken)
		{
			sqs.Deleted.Enqueue(receiptHandle);
			return Task.CompletedTask;
		}

		public Task DeadLetterAsync(string queueUrl, SqsDelivery delivery, string reason, CancellationToken cancellationToken)
		{
			sqs.DeadLetterTries.Enqueue(delivery.ReceiptHandle);
			if (sqs.DeadLetterFailure is not null)
			{
				return Task.FromException(sqs.DeadLetterFailure);
			}

			// The message is still there when its dead letter is stored
			Assert.DoesNotContain(delivery.ReceiptHandle, sqs.Deleted);
			sqs.DeadLetters.Enqueue((queueUrl, delivery.ReceiptHandle, reason));
			return Task.CompletedTask;
		}

		public void Dispose()
		{
			// Nothing is held.
		}
	}
}
