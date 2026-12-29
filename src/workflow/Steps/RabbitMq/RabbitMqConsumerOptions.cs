// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>The options of one consumer, named by the name given to <c>AddRabbitMqWorkflowConsumer</c>.</summary>
public sealed class RabbitMqConsumerOptions
{
	/// <summary>Initializes a new instance of the <see cref="RabbitMqConsumerOptions"/> class.</summary>
	public RabbitMqConsumerOptions()
		: this(new WorkflowTriggerOptions())
	{
	}

	internal RabbitMqConsumerOptions(WorkflowTriggerOptions trigger) => Trigger = trigger;

	/// <summary>Gets or sets the name of a connection of type <c>rabbitmq</c>.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string Connection { get; set; } = "";

	/// <summary>Gets or sets the queue to consume.</summary>
	/// <value>Empty by default, which fails at start. The consumer declares no queue.</value>
	public string Queue { get; set; } = "";

	/// <summary>Gets or sets the queue that a rejected message is published to.</summary>
	/// <value><see langword="null"/> by default. Set this or <see cref="UseBrokerDeadLettering"/>, not both.</value>
	public string? DeadLetterQueue { get; set; }

	/// <summary>Gets or sets whether a rejected message is rejected without requeue, for the dead letter policy of the broker to take.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool UseBrokerDeadLettering { get; set; }

	/// <summary>Gets what a message does in the workflow engine.</summary>
	/// <value>Options that the consumer registers under its own name.</value>
	public WorkflowTriggerOptions Trigger { get; }
}
