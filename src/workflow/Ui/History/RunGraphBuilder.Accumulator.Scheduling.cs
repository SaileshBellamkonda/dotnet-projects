// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

public static partial class RunGraphBuilder
{
	private sealed partial class Accumulator
	{
		private void Start(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			_nodes[0] = _nodes[0] with
			{
				State = RunGraphNodeState.Completed,
				Name = ReadString(raw, "name"),
				Version = ReadString(raw, "version"),
				Input = ReadPayload(raw, "input"),
				SequenceNumber = entry.SequenceNumber,
				StartedAt = entry.Timestamp,
				EndedAt = entry.Timestamp,
			};
			SetDeadline(ReadTime(raw, "deadline"));
		}

		private void SetDeadline(DateTimeOffset? dueAt)
		{
			if (dueAt is { } value)
			{
				_nodes[0] = _nodes[0] with { Deadline = new RunGraphDeadline { DueAt = value } };
			}
		}

		private void ScheduleStep(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			_ = TryRead(raw, "limit", out JsonElement limit);
			RunGraphNode node = CreateNode(entry, RunGraphNodeKind.Step, RunGraphNodeState.Scheduled, raw) with
			{
				Attempt = ReadInt(raw, "attempt"),
				LimitName = ReadString(limit, "name"),
				LimitKey = ReadString(limit, "key"),
				FairnessKey = ReadString(raw, "fairnessKey"),
			};
			if (node.Attempt is not { } attempt)
			{
				Schedule(entry, node);
				return;
			}

			// A summary read holds a preview and a size in place of the input.
			(string? Input, long? Size) input = (entry.PayloadPreview ?? node.Input, entry.PayloadSize);
			int? previous = FindPreviousAttempt(node, attempt, input);

			if (Schedule(entry, previous is { } found ? node with { PreviousAttemptId = _nodes[found].Id } : node) is { } index)
			{
				_attemptInputs[index] = input;
				if (previous is { } retried)
				{
					_retried.Add(retried);
				}
			}
		}

		private int? FindPreviousAttempt(RunGraphNode next, int attempt, (string? Input, long? Size) input)
		{
			int? other = null;
			for (int index = 0; index < _nodes.Count; index++)
			{
				RunGraphNode candidate = _nodes[index];
				if (candidate is not { Kind: RunGraphNodeKind.Step, State: RunGraphNodeState.Failed }
					|| candidate.Attempt != attempt - 1
					|| _retried.Contains(index)
					|| !string.Equals(candidate.Name, next.Name, StringComparison.Ordinal)
					|| !string.Equals(candidate.Version, next.Version, StringComparison.Ordinal))
				{
					continue;
				}

				if (_attemptInputs.GetValueOrDefault(index) == input)
				{
					return index;
				}

				other ??= index;
			}

			return other;
		}

		private int? Schedule(WorkflowHistoryEventResponse entry, RunGraphNode node)
		{
			if (Ended)
			{
				return null;
			}

			int index = _nodes.Count;
			_nodes.Add(node);
			Link(BatchSources(), node.Id);

			if (entry.EventId is { } taskId)
			{
				_tasks[taskId] = index;
			}

			return index;
		}

		private void CreateTimer(WorkflowHistoryEventResponse entry, JsonElement raw)
		{
			DateTimeOffset? fireAt = ReadTime(raw, "fireAt");
			if (TryRead(raw, "isExecutionDeadline", out JsonElement isDeadline) && isDeadline.ValueKind == JsonValueKind.True)
			{
				if (!Ended)
				{
					// A later deadline supersedes an earlier one, whose timer may still fire and means nothing.
					_deadlineTimerId = entry.EventId;
					SetDeadline(fireAt);
				}

				return;
			}

			string? eventName = ReadString(raw, "eventName");
			RunGraphNodeKind kind = eventName is null ? RunGraphNodeKind.Timer : RunGraphNodeKind.EventWait;
			RunGraphNode node = CreateNode(entry, kind, RunGraphNodeState.Waiting, raw) with { Name = eventName, DueAt = fireAt };

			if (Schedule(entry, node) is { } index && eventName is not null)
			{
				_eventWaits.Add(index);
			}
		}
	}
}
