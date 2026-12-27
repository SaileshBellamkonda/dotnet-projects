// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Testing.Internal;

/// <summary>
/// Finds what a replay over a whole history leaves to differ: the engine checks only the work a history records, not work
/// added after it, nor how the execution ends.
/// </summary>
internal static class ReplayFindings
{
	/// <summary>Compares what a replay asks for with what the history records.</summary>
	/// <param name="state">The replayed history.</param>
	/// <param name="actions">The actions the replay left pending.</param>
	/// <param name="serializer">The serializer the results were written with.</param>
	/// <returns>The finding, which names work and states and never a payload, or <see langword="null"/> when there is none.</returns>
	internal static string? Find(WorkflowReplayState state, IReadOnlyList<WorkflowAction> actions, IPayloadSerializer serializer)
	{
		CompleteWorkflowAction? ending = actions.OfType<CompleteWorkflowAction>().FirstOrDefault();
		if (ending?.FailureDetails is { Category: FailureCategory.NonDeterminism } mismatch)
		{
			return mismatch.ErrorMessage;
		}

		// A version key the history has not seen is how a change is made safely, so recording one is no finding.
		string[] added = [.. actions.Where(static action => action is not (CompleteWorkflowAction or RecordVersionAction)).Select(Describe)];
		if (added.Length > 0)
		{
			return $"The code asks for work that the history does not record: {string.Join(", ", added)}.";
		}

		ExecutionCompletedRecord? recorded = state.ExecutionCompletedEvent;
		if (recorded is null)
		{
			return ending is null ? null : $"The code ends the workflow as {ending.Status} where the history shows it still running.";
		}

		if (ending is null)
		{
			return $"The history records that the workflow ended as {recorded.Status}, and the code does not end it.";
		}

		if (ending.Status != recorded.Status)
		{
			return $"The history records that the workflow ended as {recorded.Status}, and the code ends it as {ending.Status}.";
		}

		// What a failed or terminated execution holds as its result is a message for people, which may be reworded.
		return recorded.Status is WorkflowStatus.Completed or WorkflowStatus.ContinuedAsNew && !SameValue(serializer, recorded.Result, ending.Result)
			? "The code ends the workflow with another result than the history records."
			: null;
	}

	private static string Describe(WorkflowAction action) => action switch
	{
		ScheduleStepAction step => $"the step '{step.Name}'",
		CreateSubWorkflowAction child => $"the sub-workflow '{child.Name}'",
		CreateTimerAction => "a timer",
		SendEventAction sent => $"sending the event '{sent.EventName}'",
		CallEntityAction call => $"the entity operation '{call.OperationName}'",
		RequestApprovalAction approval => $"an approval of group '{approval.GroupName}'",
		CancelApprovalAction => "canceling an approval",
		LockEntitiesAction => "locking entities",
		ReleaseEntityLocksAction => "releasing entity locks",
		_ => action.GetType().Name,
	};

	// Equal as JSON values, so that the order of members and the layout do not count.
	private static bool SameValue(IPayloadSerializer serializer, string? recorded, string? replayed)
		=> string.Equals(recorded, replayed, StringComparison.Ordinal)
			|| (Canonical(serializer, recorded) is { } first && string.Equals(first, Canonical(serializer, replayed), StringComparison.Ordinal));

	private static string? Canonical(IPayloadSerializer serializer, string? payload)
	{
		if (string.IsNullOrEmpty(payload))
		{
			return null;
		}

		try
		{
			// Read with the serializer of the host, which may wrap or encrypt the JSON.
			if (serializer.Deserialize(payload, typeof(JsonElement)) is not JsonElement value)
			{
				return null;
			}

			using MemoryStream target = new();
			using (Utf8JsonWriter writer = new(target))
			{
				Write(writer, value);
			}

			return Encoding.UTF8.GetString(target.ToArray());
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or FormatException)
		{
			return null;
		}
	}

	private static void Write(Utf8JsonWriter writer, JsonElement value)
	{
		switch (value.ValueKind)
		{
			case JsonValueKind.Object:
				writer.WriteStartObject();
				foreach (JsonProperty member in value.EnumerateObject().OrderBy(static member => member.Name, StringComparer.Ordinal))
				{
					writer.WritePropertyName(member.Name);
					Write(writer, member.Value);
				}

				writer.WriteEndObject();
				break;
			case JsonValueKind.Array:
				writer.WriteStartArray();
				foreach (JsonElement item in value.EnumerateArray())
				{
					Write(writer, item);
				}

				writer.WriteEndArray();
				break;
			default:
				value.WriteTo(writer);
				break;
		}
	}
}
