// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>Consumes the queue of one subscription and hands its messages to the trigger processor.</summary>
/// <param name="name">The name of the subscription.</param>
/// <param name="options">The options, read under <paramref name="name"/>.</param>
/// <param name="processor">Turns a message into a start or an event.</param>
/// <param name="connections">Looks up the connection.</param>
/// <param name="connector">Opens the link.</param>
internal sealed class RabbitMqConsumer(
	string name, IOptionsMonitor<RabbitMqConsumerOptions> options, IWorkflowTriggerProcessor processor, IConnectionSource connections,
	RabbitMqConnector connector) : BackgroundService
{
	/// <summary>Gets the name of the subscription.</summary>
	public string Name { get; } = name;

	/// <summary>Gets the options of the consumers.</summary>
	public IOptionsMonitor<RabbitMqConsumerOptions> Options { get; } = options;

	/// <summary>Gets the trigger processor.</summary>
	public IWorkflowTriggerProcessor Processor { get; } = processor;

	/// <summary>Gets the lookup of connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets what opens the link.</summary>
	public RabbitMqConnector Connector { get; } = connector;

	/// <inheritdoc/>
	protected override Task ExecuteAsync(CancellationToken stoppingToken) => throw new NotImplementedException();
}
