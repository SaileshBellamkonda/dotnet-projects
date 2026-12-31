// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Text;

using GoldBull.Workflow.Steps.RabbitMq.Internal;

using RabbitMQ.Client;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>Stands in for the client library: counts the connections, keeps what is published and fails when told to.</summary>
internal sealed class FakeRabbitMqBroker
{
	/// <summary>Gets the settings of every connection that was asked for.</summary>
	public List<RabbitMqConnectionSettings> Connections { get; } = [];

	/// <summary>Gets what was published.</summary>
	public List<RabbitMqPublishRequestV1> Published { get; } = [];

	/// <summary>Gets or sets the failure of opening a connection.</summary>
	public Exception? ConnectFailure { get; set; }

	/// <summary>Gets or sets the failure that answers a publish.</summary>
	public Exception? PublishFailure { get; set; }

	/// <summary>Gets or sets how many of the next connections fail.</summary>
	public int ConnectFailures { get; set; }

	/// <summary>Gets the queues that were subscribed to, with their prefetch.</summary>
	public List<(string Queue, ushort Prefetch)> Subscriptions { get; } = [];

	/// <summary>Gets the tags that were acknowledged.</summary>
	public ConcurrentQueue<ulong> Acknowledged { get; } = new();

	/// <summary>Gets the tags that were rejected.</summary>
	public ConcurrentQueue<ulong> Rejected { get; } = new();

	/// <summary>Gets the dead letters that were confirmed.</summary>
	public ConcurrentQueue<(string Queue, string Reason)> DeadLetters { get; } = new();

	/// <summary>Gets or sets the failure of an acknowledgement, on a channel that stays open.</summary>
	public Exception? AcknowledgeFailure { get; set; }

	/// <summary>Gets or sets how many of the next dead letters are not confirmed.</summary>
	public int DeadLetterFailures { get; set; }

	/// <summary>Gets how many dead letters were tried.</summary>
	public int DeadLetterTries { get; private set; }

	private Func<IRabbitMqSubscription, RabbitMqDelivery, Task>? _handle;

	private Link? _subscribed;

	private TaskCompletionSource<string> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Ends the current subscription, as a cancel of the broker, a closed channel or a lost connection does.</summary>
	public void CloseSubscription(string reason) => _closed.TrySetResult(reason);

	/// <summary>Gets whether a consumer has subscribed.</summary>
	public bool IsSubscribed => _handle is not null;

	/// <summary>Hands a delivery to the subscriber.</summary>
	public Task DeliverAsync(ulong tag, string body = "{}", string? messageId = "id-1")
		=> _handle!(_subscribed!, new RabbitMqDelivery
		{
			Tag = tag,
			Message = new WorkflowTriggerMessage(messageId, "orders", "application/json", Encoding.UTF8.GetBytes(body), new Dictionary<string, string>(), SentAt: null),
			Properties = new BasicProperties(),
		});

	/// <summary>Gets or sets whether the links opened so far are lost.</summary>
	public bool Closed { get; set; }

	/// <summary>Gets how many links were disposed.</summary>
	public int DisposedLinks { get; private set; }

	public Task<IRabbitMqLink> ConnectAsync(RabbitMqConnectionSettings settings, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Connections.Add(settings);
		Closed = false;
		if (ConnectFailures > 0)
		{
			ConnectFailures--;
			return Task.FromException<IRabbitMqLink>(new IOException("refused"));
		}

		return ConnectFailure is null ? Task.FromResult<IRabbitMqLink>(Open()) : Task.FromException<IRabbitMqLink>(ConnectFailure);
	}

	private Link Open() => new(this);

	private Task PublishAsync(RabbitMqPublishRequestV1 request)
	{
		Published.Add(request);
		return PublishFailure is null ? Task.CompletedTask : Task.FromException(PublishFailure);
	}

	private sealed class Link(FakeRabbitMqBroker broker) : IRabbitMqLink, IRabbitMqSubscription
	{
		public Task<string> Closed => broker._closed.Task;

		public Task<IRabbitMqSubscription> SubscribeAsync(
			string queue, ushort prefetch, Func<IRabbitMqSubscription, RabbitMqDelivery, Task> handle, CancellationToken cancellationToken)
		{
			broker.Subscriptions.Add((queue, prefetch));
			broker._subscribed = this;
			broker._closed = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
			broker._handle = handle;
			return Task.FromResult<IRabbitMqSubscription>(new Subscription(this));
		}

		public Task DeadLetterAsync(string queue, RabbitMqDelivery delivery, string reason, CancellationToken cancellationToken)
		{
			broker.DeadLetterTries++;
			if (broker.DeadLetterFailures > 0)
			{
				broker.DeadLetterFailures--;
				return Task.FromException(new IOException("returned"));
			}

			broker.DeadLetters.Enqueue((queue, reason));
			return Task.CompletedTask;
		}

		public Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken)
		{
			if (broker.AcknowledgeFailure is { } failure)
			{
				return Task.FromException(failure);
			}

			broker.Acknowledged.Enqueue(deliveryTag);
			return Task.CompletedTask;
		}

		public Task RejectAsync(ulong deliveryTag, CancellationToken cancellationToken)
		{
			broker.Rejected.Enqueue(deliveryTag);
			return Task.CompletedTask;
		}

		public bool IsOpen => !broker.Closed;

		public Task PublishAsync(RabbitMqPublishRequestV1 request, CancellationToken cancellationToken) => broker.PublishAsync(request);

		public ValueTask DisposeAsync()
		{
			broker.DisposedLinks++;
			return ValueTask.CompletedTask;
		}

		private sealed class Subscription(Link link) : IRabbitMqSubscription
		{
			public Task<string> Closed { get; } = link.Closed;

			public Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken) => link.AcknowledgeAsync(deliveryTag, cancellationToken);

			public Task RejectAsync(ulong deliveryTag, CancellationToken cancellationToken) => link.RejectAsync(deliveryTag, cancellationToken);

			public ValueTask DisposeAsync() => ValueTask.CompletedTask;
		}
	}
}
