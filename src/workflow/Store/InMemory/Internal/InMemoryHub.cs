// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The data of one task hub. Each collection stands for a table of the PostgreSQL store.
/// </summary>
internal sealed class InMemoryHub
{
	private long _sequence;

	/// <summary>Gets the instances, by instance id.</summary>
	internal Dictionary<string, InMemoryInstance> Instances { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the executions, by instance id and then execution id.</summary>
	internal Dictionary<string, Dictionary<string, InMemoryExecution>> Executions { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the history payloads by instance id and execution id, ordered by sequence number.</summary>
	internal Dictionary<(string InstanceId, string ExecutionId), SortedList<long, string>> History { get; } = [];

	/// <summary>Gets the queued messages, by target instance id. A target need not have an instance.</summary>
	internal Dictionary<string, List<InMemoryMessage>> Inboxes { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the scheduled steps, by message id.</summary>
	internal Dictionary<Guid, InMemoryStepMessage> StepMessages { get; } = [];

	/// <summary>Gets the step limits, by name.</summary>
	internal Dictionary<string, WorkflowLimitDefinition> Limits { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the use of each rated limit, by limit name and key.</summary>
	internal Dictionary<(string Name, string? Key), InMemoryRate> Rates { get; } = [];

	/// <summary>Gets or sets the fairness settings, or <see langword="null"/> when none were stored.</summary>
	internal WorkflowFairnessSettings? FairnessSettings { get; set; }

	/// <summary>Gets the configured fairness keys, by key.</summary>
	internal Dictionary<string, WorkflowFairnessKey> FairnessKeys { get; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the clock of each queue of weighted order, the tag of its latest service. The queue of a level without a limit
	/// name is the one of its ready steps.
	/// </summary>
	internal Dictionary<(WorkflowStepPriority Priority, string? LimitName, string? LimitKey), long> Clocks { get; } = [];

	/// <summary>Gets the run logs, by instance id and execution id.</summary>
	internal Dictionary<(string InstanceId, string ExecutionId), InMemoryLogStream> Logs { get; } = [];

	/// <summary>Gets the registered workers, by worker id.</summary>
	internal Dictionary<string, InMemoryWorker> Workers { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the approvals, by approval id. Each is replaced, not changed, when it moves on.</summary>
	internal Dictionary<string, WorkflowApproval> Approvals { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the notices about approvals that are still to be delivered, by notice id.</summary>
	internal Dictionary<Guid, InMemoryApprovalNotice> ApprovalNotices { get; } = [];

	/// <summary>Gets the schedules, by schedule id.</summary>
	internal Dictionary<string, InMemorySchedule> Schedules { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the published connector versions, by name and version.</summary>
	internal Dictionary<(string Name, int Version), InMemoryConnector> Connectors { get; } = [];

	/// <summary>Gets the next number of the order in which the hub queued its messages, steps and notices.</summary>
	/// <returns>A number above every one returned before.</returns>
	internal long NextSequence() => ++_sequence;

	/// <summary>Gets an execution, or <see langword="null"/>.</summary>
	/// <param name="instanceId">The instance id.</param>
	/// <param name="executionId">The execution id.</param>
	/// <returns>The execution, or <see langword="null"/> when the hub holds none with these ids.</returns>
	internal InMemoryExecution? FindExecution(string instanceId, string executionId)
		=> Executions.TryGetValue(instanceId, out Dictionary<string, InMemoryExecution>? executions)
			? executions.GetValueOrDefault(executionId)
			: null;

	/// <summary>Adds an execution. One that the hub already holds under the same ids stays as it is.</summary>
	/// <param name="execution">The execution to add.</param>
	/// <returns><see langword="true"/> when the execution was added.</returns>
	internal bool TryAddExecution(InMemoryExecution execution)
	{
		if (!Executions.TryGetValue(execution.InstanceId, out Dictionary<string, InMemoryExecution>? executions))
		{
			executions = new(StringComparer.Ordinal);
			Executions.Add(execution.InstanceId, executions);
		}

		return executions.TryAdd(execution.ExecutionId, execution);
	}

	/// <summary>Queues a message.</summary>
	/// <param name="targetInstanceId">The instance the message is for.</param>
	/// <param name="payload">The serialized message.</param>
	/// <param name="availableAt">When the message can be delivered.</param>
	/// <param name="now">The time of the operation that queues it.</param>
	/// <param name="revivesTerminalInstance">Whether the message makes a failed instance claimable again.</param>
	/// <param name="revivesForRerun">Whether the message makes a finished instance claimable for a rerun.</param>
	/// <param name="approvalId">The approval the message times out, or <see langword="null"/>.</param>
	internal void Enqueue(string targetInstanceId, string payload, DateTime availableAt, DateTime now, bool revivesTerminalInstance = false, bool revivesForRerun = false, string? approvalId = null)
	{
		if (!Inboxes.TryGetValue(targetInstanceId, out List<InMemoryMessage>? inbox))
		{
			inbox = [];
			Inboxes.Add(targetInstanceId, inbox);
		}

		inbox.Add(new InMemoryMessage(Guid.NewGuid(), NextSequence(), payload, availableAt, now, revivesTerminalInstance, revivesForRerun, approvalId));
	}

	/// <summary>Removes the messages of one inbox that match.</summary>
	/// <param name="targetInstanceId">The instance whose inbox it is.</param>
	/// <param name="match">Tells which messages to remove.</param>
	internal void RemoveMessages(string targetInstanceId, Predicate<InMemoryMessage> match)
	{
		if (Inboxes.TryGetValue(targetInstanceId, out List<InMemoryMessage>? inbox) && inbox.RemoveAll(match) > 0 && inbox.Count == 0)
		{
			Inboxes.Remove(targetInstanceId);
		}
	}
}
