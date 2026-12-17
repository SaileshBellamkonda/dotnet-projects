// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

public static partial class RunGraphBuilder
{
	private sealed partial class Accumulator
	{
		private void RequestApproval(WorkflowHistoryEventResponse entry, JsonElement raw)
			=> Schedule(entry, CreateNode(entry, RunGraphNodeKind.Approval, RunGraphNodeState.Waiting, raw) with
			{
				Name = ReadString(raw, "groupName"),
				ApprovalId = ReadString(raw, "approvalId"),
				Description = ReadString(raw, "description"),
				DueAt = ReadTime(raw, "expiresAt"),
			});

		// By task id and then by approval id, as the engine matches it.
		private bool TryFindApproval(JsonElement raw, out int index)
			=> TryFindOpen(ReadInt(raw, "taskScheduledId"), out index)
				&& _nodes[index].Kind == RunGraphNodeKind.Approval
				&& string.Equals(_nodes[index].ApprovalId, ReadString(raw, "approvalId"), StringComparison.Ordinal);

		private void Decide(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			RunGraphNodeState? decided = ReadString(raw, "decision") switch
			{
				"Approve" => RunGraphNodeState.Approved,
				"Deny" => RunGraphNodeState.Denied,
				"TimeOut" => RunGraphNodeState.TimedOut,
				_ => null,
			};

			if (decided is not { } state || !TryFindApproval(raw, out int index))
			{
				return;
			}

			Resolve(index, _nodes[index] with
			{
				State = state,
				DecisionReason = ReadString(raw, "reason"),
				DecidedBy = ReadString(raw, "decidedBy"),
				OutcomeSequenceNumber = entry.SequenceNumber,
				EndedAt = entry.Timestamp,
			});
		}

		private void Withdraw(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			if (TryFindApproval(raw, out int index))
			{
				// Not among what finished: the work the same turn schedules does not follow from the withdrawal.
				_nodes[index] = _nodes[index] with
				{
					State = RunGraphNodeState.Canceled,
					OutcomeSequenceNumber = entry.SequenceNumber,
					EndedAt = entry.Timestamp,
				};
			}
		}

		private bool TryFindOpen(int? taskId, out int index)
		{
			index = 0;
			return taskId is { } id
				&& _tasks.TryGetValue(id, out index)
				&& _nodes[index].State is RunGraphNodeState.Scheduled or RunGraphNodeState.Waiting;
		}

		private void Resolve(int index, RunGraphNode resolved)
		{
			CloseBatch();
			_nodes[index] = resolved;
			_finished.Add(index);
		}
	}
}
