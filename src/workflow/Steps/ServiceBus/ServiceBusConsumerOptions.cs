// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>The options of one consumer, named by the name given to <c>AddServiceBusWorkflowConsumer</c>.</summary>
/// <remarks>A consumer reads either a <see cref="Queue"/>, or a <see cref="Subscription"/> of a <see cref="Topic"/>.</remarks>
public sealed class ServiceBusConsumerOptions
{
	/// <summary>Initializes a new instance of the <see cref="ServiceBusConsumerOptions"/> class.</summary>
	public ServiceBusConsumerOptions()
		: this(new WorkflowTriggerOptions())
	{
	}

	internal ServiceBusConsumerOptions(WorkflowTriggerOptions trigger) => Trigger = trigger;

	/// <summary>Gets or sets the name of a connection of type <c>servicebus</c>.</summary>
	/// <value>Empty by default, which fails at start.</value>
	public string Connection { get; set; } = "";

	/// <summary>Gets or sets the queue to consume.</summary>
	/// <value>Empty by default. Set it, or <see cref="Topic"/> and <see cref="Subscription"/>.</value>
	public string Queue { get; set; } = "";

	/// <summary>Gets or sets the topic of the subscription to consume.</summary>
	/// <value>Empty by default.</value>
	public string Topic { get; set; } = "";

	/// <summary>Gets or sets the subscription to consume.</summary>
	/// <value>Empty by default.</value>
	public string Subscription { get; set; } = "";

	/// <summary>Gets or sets how long the lock of a held message is renewed, for example while the workflow store is away.</summary>
	/// <value>One hour by default.</value>
	public TimeSpan MaxLockRenewalDuration { get; set; } = TimeSpan.FromHours(1);

	/// <summary>Gets what a message does in the workflow engine.</summary>
	/// <value>Options that the consumer registers under its own name.</value>
	public WorkflowTriggerOptions Trigger { get; }
}
