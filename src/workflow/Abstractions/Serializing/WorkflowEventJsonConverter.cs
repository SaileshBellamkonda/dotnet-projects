// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Polymorphically serializes and deserializes <see cref="WorkflowEvent"/>-typed references by their concrete
/// runtime type, discriminated by the persisted <c>eventType</c> field.
/// </summary>
/// <remarks>
/// <see cref="CanConvert(Type)"/> claims only the abstract <see cref="WorkflowEvent"/> base — never a concrete
/// subtype — so a nested <see cref="JsonSerializer.Serialize(Utf8JsonWriter, object?, Type, JsonSerializerOptions)"/>
/// call keyed on a concrete type never re-enters this converter, avoiding infinite recursion without needing a
/// "write raw" escape hatch. STJ's built-in <see cref="JsonPolymorphicAttribute"/> was considered and rejected:
/// it would collide with each concrete type's own real <c>eventType</c> property and impose
/// discriminator-first field ordering, neither of which this hand-written converter is constrained by.
/// </remarks>
public sealed class WorkflowEventJsonConverter : JsonConverter<WorkflowEvent>
{
	/// <inheritdoc/>
	public override bool CanConvert(Type typeToConvert) => typeToConvert == typeof(WorkflowEvent);

	/// <inheritdoc/>
	public override WorkflowEvent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		// A peek-then-deserialize split, not a parse-into-a-DOM-then-reparse one: Utf8JsonReader is a ref struct,
		// copyable by value, so scanning a copy for the discriminator costs a cheap property-name walk (Skip()
		// past everything else, no JsonDocument/JsonElement ever materialized) while the original reader - still
		// sitting at the object's start - is handed straight to JsonSerializer.Deserialize for the one real,
		// necessary token pass. This runs on every history event and every message on every dispatch, so avoiding
		// a second full-object parse (JsonElement.Deserialize re-lexes its own raw bytes through a fresh reader)
		// matters here in a way it would not for a cold path.
		Utf8JsonReader discriminatorReader = reader;
		string discriminator = ReadDiscriminator(ref discriminatorReader);
		if (!Enum.TryParse(discriminator, ignoreCase: true, out WorkflowEventType eventType))
		{
			throw new JsonException($"'{discriminator}' is not a recognized {nameof(WorkflowEventType)} value.");
		}

		Type concreteType = eventType switch
		{
			WorkflowEventType.ExecutionStarted => typeof(ExecutionStartedRecord),
			WorkflowEventType.ExecutionCompleted => typeof(ExecutionCompletedRecord),
			WorkflowEventType.ExecutionFailed => throw new NotSupportedException(
				$"'{WorkflowEventType.ExecutionFailed}' has no concrete {nameof(WorkflowEvent)} type — execution failure is represented via {nameof(ExecutionCompletedRecord)}."),
			WorkflowEventType.ExecutionTerminated => typeof(ExecutionTerminatedRecord),
			WorkflowEventType.StepScheduled => typeof(StepScheduledRecord),
			WorkflowEventType.StepCompleted => typeof(StepCompletedRecord),
			WorkflowEventType.StepFailed => typeof(StepFailedRecord),
			WorkflowEventType.SubWorkflowCreated => typeof(SubWorkflowCreatedRecord),
			WorkflowEventType.SubWorkflowCompleted => typeof(SubWorkflowCompletedRecord),
			WorkflowEventType.SubWorkflowFailed => typeof(SubWorkflowFailedRecord),
			WorkflowEventType.TimerCreated => typeof(TimerCreatedRecord),
			WorkflowEventType.TimerFired => typeof(TimerFiredRecord),
			WorkflowEventType.TurnStarted => typeof(TurnStartedRecord),
			WorkflowEventType.TurnCompleted => typeof(TurnCompletedRecord),
			WorkflowEventType.EventSent => typeof(EventSentRecord),
			WorkflowEventType.EventRaised => typeof(EventRaisedRecord),
			WorkflowEventType.ContinueAsNew => typeof(ContinueAsNewRecord),
			WorkflowEventType.ExecutionSuspended => typeof(ExecutionSuspendedRecord),
			WorkflowEventType.ExecutionResumed => typeof(ExecutionResumedRecord),
			WorkflowEventType.ExecutionRewound => typeof(ExecutionRewoundRecord),
			WorkflowEventType.EntityCallScheduled => typeof(EntityCallScheduledRecord),
			WorkflowEventType.EntityCallCompleted => typeof(EntityCallCompletedRecord),
			WorkflowEventType.EntityCallFailed => typeof(EntityCallFailedRecord),
			WorkflowEventType.EntityLockRequested => typeof(EntityLockRequestedRecord),
			WorkflowEventType.EntityLockGranted => typeof(EntityLockGrantedRecord),
			WorkflowEventType.EntityLockReleased => typeof(EntityLockReleasedRecord),
			WorkflowEventType.EntityLockForceReleased => typeof(EntityLockForceReleasedRecord),
			WorkflowEventType.VersionRecorded => typeof(VersionRecordedRecord),
			WorkflowEventType.ApprovalRequested => typeof(ApprovalRequestedRecord),
			WorkflowEventType.ApprovalResolved => typeof(ApprovalResolvedRecord),
			WorkflowEventType.ApprovalCanceled => typeof(ApprovalCanceledRecord),
			WorkflowEventType.ExecutionRerun => typeof(ExecutionRerunRecord),
			_ => throw new NotSupportedException($"Unrecognized {nameof(WorkflowEventType)} value: '{eventType}'."),
		};

		return (WorkflowEvent)JsonSerializer.Deserialize(ref reader, concreteType, options)!;
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, WorkflowEvent value, JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(value);

		JsonSerializer.Serialize(writer, value, value.GetType(), options);
	}

	/// <summary>Scans a standalone copy of the reader for the <c>eventType</c> discriminator, leaving the caller's
	/// own reader untouched at the object's start so it can still be handed to <see cref="JsonSerializer"/>
	/// directly for the real deserialize pass.</summary>
	private static string ReadDiscriminator(ref Utf8JsonReader reader)
	{
		while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
		{
			bool isDiscriminator = string.Equals(reader.GetString(), "eventType", StringComparison.OrdinalIgnoreCase);

			reader.Read(); // move onto the property's value
			if (isDiscriminator)
			{
				return reader.GetString()
					?? throw new JsonException("The 'eventType' discriminator field was present but null.");
			}

			reader.Skip();
		}

		throw new JsonException("Expected an 'eventType' discriminator field to determine the concrete WorkflowEvent type.");
	}
}
