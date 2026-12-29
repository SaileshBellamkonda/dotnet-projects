// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.RabbitMq.Internal;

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

	/// <summary>Gets or sets whether the links opened so far are lost.</summary>
	public bool Closed { get; set; }

	/// <summary>Gets how many links were disposed.</summary>
	public int DisposedLinks { get; private set; }

	public Task<IRabbitMqLink> ConnectAsync(RabbitMqConnectionSettings settings, CancellationToken cancellationToken)
	{
		Connections.Add(settings);
		Closed = false;
		return ConnectFailure is null ? Task.FromResult<IRabbitMqLink>(Open()) : Task.FromException<IRabbitMqLink>(ConnectFailure);
	}

	private Link Open() => new Link(this);

	private Task PublishAsync(RabbitMqPublishRequestV1 request)
	{
		Published.Add(request);
		return PublishFailure is null ? Task.CompletedTask : Task.FromException(PublishFailure);
	}

	private sealed class Link(FakeRabbitMqBroker broker) : IRabbitMqLink
	{
		public bool IsOpen => !broker.Closed;

		public Task PublishAsync(RabbitMqPublishRequestV1 request, CancellationToken cancellationToken) => broker.PublishAsync(request);

		public ValueTask DisposeAsync()
		{
			broker.DisposedLinks++;
			return ValueTask.CompletedTask;
		}
	}
}
