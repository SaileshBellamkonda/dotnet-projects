// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlConcurrencyStressTests
{
	#region Rounds

	/// <summary>
	/// Starts every call of a round from one gate and waits for all of them. The calls of one round overlap; two rounds never do,
	/// so nothing is in flight when the next one starts.
	/// </summary>
	private async Task RunRoundAsync(RoundPlan round, Shape shapes, Recorder recorder, CancellationToken cancellationToken)
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		List<Task> tasks = [];
		int slot = 0;

		if (shapes.HasFlag(Shape.BatchedSends))
		{
			for (int variant = 0; variant < 3; variant++)
			{
				IReadOnlyList<WorkflowOutboundMessage> batch = BuildBatchedSend(round, variant);
				string key = $"batch{variant}";
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.BatchedSends, round.Number, key, Allowed.Nothing, () => Store.SendMessagesAsync(batch, cancellationToken), cancellationToken)));
			}
		}

		if (shapes.HasFlag(Shape.BootstrapSends))
		{
			IReadOnlyList<WorkflowOutboundMessage> batch = BuildBootstrapSend(round);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.BootstrapSends, round.Number, "bootstrap-batch", Allowed.Nothing, () => Store.SendMessagesAsync(batch, cancellationToken), cancellationToken)));
		}

		if (shapes.HasFlag(Shape.Creates))
		{
			foreach (string freshId in round.FreshIds)
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.Creates, round.Number, freshId, Allowed.Nothing, () => Store.CreateWorkflowAsync(NewCreateRequest(freshId, []), cancellationToken), cancellationToken)));
			}

			// The first child is also started by the bootstraps, which may create it first: a lost creation is not a failure.
			string childId = round.ChildIds.Order(StringComparer.Ordinal).First();
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.Creates, round.Number, childId, Allowed.InstanceExists, () => Store.CreateWorkflowAsync(NewCreateRequest(childId, []), cancellationToken), cancellationToken)));
		}

		foreach (TerminalSlot terminal in round.Terminals)
		{
			Func<Task> replace = () => recorder.RunAsync(Shape.Replaces, round.Number, terminal.InstanceId, Allowed.Nothing, () => Store.CreateWorkflowAsync(NewCreateRequest(terminal.InstanceId, [WorkflowStatus.Failed]), cancellationToken), cancellationToken);
			Func<Task> complete = () => recorder.RunAsync(Shape.StepCompletions, round.Number, terminal.InstanceId, Allowed.StepMissing, () => Store.CompleteStepAsync(BuildCompletion(terminal), cancellationToken), cancellationToken);

			// Which of the two is released first alternates, so neither shape always has the head start.
			bool replaceFirst = round.Number % 2 == 0;
			if (shapes.HasFlag(Shape.Replaces) && replaceFirst)
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), replace));
			}

			if (shapes.HasFlag(Shape.StepCompletions))
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), complete));
			}

			if (shapes.HasFlag(Shape.Replaces) && !replaceFirst)
			{
				tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), replace));
			}
		}

		for (int index = 0; index < round.BootstrapParents.Count; index++)
		{
			// The first parent starts its children ascending, the second descending: guaranteed opposite orders.
			ParentSlot parent = round.BootstrapParents[index];
			WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(parent.Claim, WorkflowStatus.Running, BuildBootstrapMessages(round, descending: index % 2 == 1), stepMessages: [], history: []);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.BootstrapCheckpoints, round.Number, parent.InstanceId, Allowed.Nothing, () => Store.CheckpointWorkflowAsync(checkpoint, cancellationToken), cancellationToken)));
		}

		for (int index = 0; index < round.MutualParents.Count; index++)
		{
			// Each parent messages the other two, next one first for the first parent, and so on around the ring, so that every
			// pair of parents messages each other and the three together form a cycle too.
			ParentSlot parent = round.MutualParents[index];
			string[] targets = [.. Enumerable.Range(1, round.MutualParents.Count - 1).Select(offset => round.MutualParents[(index + offset) % round.MutualParents.Count].InstanceId)];
			WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(parent.Claim, WorkflowStatus.Running, [.. targets.Select(PlainEvent)], stepMessages: [], history: []);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.MutualCheckpoints, round.Number, parent.InstanceId, Allowed.Nothing, () => Store.CheckpointWorkflowAsync(checkpoint, cancellationToken), cancellationToken)));
		}

		if (round.EventParent is { } eventParent)
		{
			string[] targets = [.. round.Terminals.Select(terminal => terminal.InstanceId).Concat(round.FreshIds).Concat(round.ChildIds).Order(StringComparer.Ordinal).Reverse()];
			WorkflowStoreCheckpoint checkpoint = BuildCheckpoint(eventParent.Claim, WorkflowStatus.Running, [.. targets.Select(PlainEvent)], stepMessages: [], history: []);
			tasks.Add(StartGatedAsync(gate.Task, Jitter(round.Number, slot++), () => recorder.RunAsync(Shape.EventCheckpoints, round.Number, eventParent.InstanceId, Allowed.Nothing, () => Store.CheckpointWorkflowAsync(checkpoint, cancellationToken), cancellationToken)));
		}

		recorder.Planned(tasks.Count);
		gate.SetResult();
		await Task.WhenAll(tasks).ConfigureAwait(false);
	}

	private static async Task StartGatedAsync(Task gate, int jitterMicroseconds, Func<Task> call)
	{
		await gate.ConfigureAwait(false);
		SpinFor(jitterMicroseconds);
		await call().ConfigureAwait(false);
	}

	/// <summary>
	/// A start offset in microseconds, from zero to just over a millisecond, that follows the round and the call's place in it,
	/// so that two calls meet at a different relative offset in each round.
	/// </summary>
	private static int Jitter(int round, int slot) => ((round * 7) + (slot * 5)) % 13 * 110;

	private static void SpinFor(int microseconds)
	{
		long until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * microseconds / 1_000_000);
		while (Stopwatch.GetTimestamp() < until)
		{
			Thread.SpinWait(8);
		}
	}

	private static StepCompletion BuildCompletion(TerminalSlot terminal) => new()
	{
		MessageId = terminal.Step.MessageId,
		LockToken = terminal.Step.LockToken,
		Response = new WorkflowOutboundMessage { TargetInstanceId = terminal.InstanceId, Payload = STEP_COMPLETED_PAYLOAD },
	};

	/// <summary>
	/// One message to every target id, in the order of the variant: ascending, descending, or ascending rotated by the round.
	/// An entity is signalled with a bootstrap, as a sender outside the engine must; a finished instance is sent a rewind in
	/// the descending batch.
	/// </summary>
	private static List<WorkflowOutboundMessage> BuildBatchedSend(RoundPlan round, int variant)
	{
		string[] ordered = [.. round.SendTargets.Order(StringComparer.Ordinal)];
		if (variant == 1)
		{
			Array.Reverse(ordered);
		}
		else if (variant == 2 && ordered.Length > 0)
		{
			int by = (round.Number + 1) % ordered.Length;
			ordered = [.. ordered.Skip(by), .. ordered.Take(by)];
		}

		return [.. ordered.Select(id => EntityInstanceId.IsEntity(id)
			? EntitySignal(id)
			: new WorkflowOutboundMessage { TargetInstanceId = id, Payload = EVENT_PAYLOAD, RevivesTerminalInstance = variant == 1 && round.Terminals.Any(terminal => terminal.InstanceId == id) })];
	}

	/// <summary>A batch that starts the children and signals the entities, both in descending order, and sends to the ids that are missing.</summary>
	private static List<WorkflowOutboundMessage> BuildBootstrapSend(RoundPlan round) =>
	[
		.. round.ChildIds.Order(StringComparer.Ordinal).Reverse().Select(ChildStart),
		.. round.EntityIds.Order(StringComparer.Ordinal).Reverse().Select(EntitySignal),
		.. round.FreshIds.Select(PlainEvent),
	];

	/// <summary>What a parent's checkpoint sends: the children it starts and the entities it signals, ascending or descending.</summary>
	private static List<WorkflowOutboundMessage> BuildBootstrapMessages(RoundPlan round, bool descending)
	{
		IEnumerable<string> children = round.ChildIds.Order(StringComparer.Ordinal);
		IEnumerable<string> entities = round.EntityIds.Order(StringComparer.Ordinal);
		if (descending)
		{
			children = children.Reverse();
			entities = entities.Reverse();
		}

		return [.. children.Select(ChildStart), .. entities.Select(EntitySignal)];
	}

	private static WorkflowOutboundMessage PlainEvent(string instanceId) => new() { TargetInstanceId = instanceId, Payload = EVENT_PAYLOAD };

	private static WorkflowOutboundMessage ChildStart(string instanceId) => new() { TargetInstanceId = instanceId, Payload = START_PAYLOAD, TargetInstanceBootstrap = NewBootstrap(WORKFLOW_NAME) };

	private static WorkflowOutboundMessage EntitySignal(string instanceId) => new() { TargetInstanceId = instanceId, Payload = EVENT_PAYLOAD, TargetInstanceBootstrap = NewBootstrap(ENTITY_NAME) };

	private static WorkflowInstanceBootstrap NewBootstrap(string name) => new()
	{
		ExecutionId = Guid.NewGuid().ToString("N"),
		ExecutionCreatedAt = DateTime.UtcNow,
		Name = name,
		Version = VERSION,
	};

	#endregion
}
