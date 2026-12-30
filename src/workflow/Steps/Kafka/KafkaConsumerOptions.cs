// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>The options of one consumer, named by the name given to <c>AddKafkaWorkflowConsumer</c>.</summary>
public sealed class KafkaConsumerOptions
{
	/// <summary>Initializes a new instance of the <see cref="KafkaConsumerOptions"/> class.</summary>
	public KafkaConsumerOptions()
		: this(new WorkflowTriggerOptions())
	{
	}

	internal KafkaConsumerOptions(WorkflowTriggerOptions trigger) => Trigger = trigger;

	/// <summary>Gets or sets the name of a connection of type <c>kafka</c>.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string Connection { get; set; } = "";

	/// <summary>Gets or sets the topic to consume.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string Topic { get; set; } = "";

	/// <summary>Gets or sets the consumer group, which holds the committed offsets.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string GroupId { get; set; } = "";

	/// <summary>Gets or sets the topic that receives the records that are rejected.</summary>
	/// <value>
	/// Empty by default: a rejected record then stops its partition. A rejected record is written to this topic with its key, value and headers,
	/// and the reason in the header <c>goldbull-dead-letter-reason</c>, over the connection of the consumer.
	/// </value>
	public string DeadLetterTopic { get; set; } = "";

	/// <summary>Gets or sets where a group starts in a partition for which it has committed no offset.</summary>
	/// <value><see cref="AutoOffsetReset.Earliest"/> by default, so records produced before the first commit are not skipped.</value>
	public AutoOffsetReset AutoOffsetReset { get; set; } = AutoOffsetReset.Earliest;

	/// <summary>Gets what a record does in the workflow engine.</summary>
	/// <value>Options that the consumer registers under its own name.</value>
	public WorkflowTriggerOptions Trigger { get; }
}
