// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>The options of one consumer, named by the name given to <c>AddSqsWorkflowConsumer</c>.</summary>
public sealed class SqsConsumerOptions
{
	/// <summary>Initializes a new instance of the <see cref="SqsConsumerOptions"/> class.</summary>
	public SqsConsumerOptions()
		: this(new WorkflowTriggerOptions())
	{
	}

	internal SqsConsumerOptions(WorkflowTriggerOptions trigger) => Trigger = trigger;

	/// <summary>Gets or sets the name of a connection of type <c>sqs</c>.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string Connection { get; set; } = "";

	/// <summary>Gets or sets the name of the queue to receive from.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string Queue { get; set; } = "";

	/// <summary>Gets or sets the name of the queue that receives the messages that are rejected.</summary>
	/// <value>
	/// Empty by default, which fails at start. A rejected message is sent to this queue with its body and attributes and the reason in the message
	/// attribute <c>goldbull-dead-letter-reason</c>, over the connection of the consumer, and then deleted. A message that already has ten
	/// attributes, the most the service takes, is sent without the reason. It is a FIFO queue exactly when <see cref="Queue"/> is one.
	/// </value>
	public string DeadLetterQueue { get; set; } = "";

	/// <summary>Gets or sets how long a received message stays invisible before the consumer extends it.</summary>
	/// <value>
	/// 60 seconds by default, from 2 seconds to 12 hours, counted in whole seconds. The consumer extends a message in its dispatch at half of this
	/// time. A message that the consumer leaves, for example because the host stopped, comes again after it.
	/// </value>
	public TimeSpan VisibilityTimeout { get; set; } = TimeSpan.FromSeconds(60);

	/// <summary>Gets what a message does in the workflow engine.</summary>
	/// <value>Options that the consumer registers under its own name.</value>
	public WorkflowTriggerOptions Trigger { get; }
}
