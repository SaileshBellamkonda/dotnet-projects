// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>The counters of the triggers, on the meter of the step libraries.</summary>
/// <remarks>Both tags are closed sets: the names of the registered subscriptions and the outcomes.</remarks>
internal sealed class WorkflowTriggerMetrics
{
	// Kept: the factory owns the meter of a host and disposes it with the container.
	private readonly Meter _meter;
	private readonly Counter<long> _outcomes;
	private readonly Counter<long> _retries;

	/// <summary>Creates the counters.</summary>
	/// <param name="meterFactory">The factory of the host, or <see langword="null"/> to use the shared meter.</param>
	public WorkflowTriggerMetrics(IMeterFactory? meterFactory = null)
	{
		_meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;
		_outcomes = _meter.CreateCounter<long>("goldbull.workflow.triggers");
		_retries = _meter.CreateCounter<long>("goldbull.workflow.triggers.retries");
	}

	/// <summary>Counts a message that was settled.</summary>
	/// <param name="subscription">The name of the subscription.</param>
	/// <param name="outcome">What became of the message.</param>
	public void Settled(string subscription, WorkflowTriggerOutcome outcome)
		=> _outcomes.Add(1, new("subscription", subscription), new("outcome", Word(outcome)));

	/// <summary>Counts a dispatch that is repeated.</summary>
	/// <param name="subscription">The name of the subscription.</param>
	/// <param name="cause">The outcome of the dispatch before it.</param>
	public void Repeated(string subscription, WorkflowTriggerOutcome cause)
		=> _retries.Add(1, new("subscription", subscription), new("cause", Word(cause)));

	private static string Word(WorkflowTriggerOutcome outcome) => outcome switch
	{
		WorkflowTriggerOutcome.Accepted => "accepted",
		WorkflowTriggerOutcome.Duplicate => "duplicate",
		WorkflowTriggerOutcome.Filtered => "filtered",
		WorkflowTriggerOutcome.Rejected => "rejected",
		WorkflowTriggerOutcome.Unavailable => "unavailable",
		WorkflowTriggerOutcome.Failed => "failed",
		_ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, message: null),
	};
}
