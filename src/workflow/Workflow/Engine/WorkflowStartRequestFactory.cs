// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>Builds what the store needs to start a workflow: the create request and the start message inside it.</summary>
internal static class WorkflowStartRequestFactory
{
	/// <summary>Builds the request of one start. The caller has checked the ids, the name and the options.</summary>
	/// <param name="instance">The instance and execution ids of the new run.</param>
	/// <param name="name">The registered workflow name.</param>
	/// <param name="version">The registered version, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="serializedInput">The input as the text to store, or <see langword="null"/> for none. It is not serialized again.</param>
	/// <param name="options">Tags, start time, deadline, reuse rule and fairness key, or <see langword="null"/> for the defaults.</param>
	/// <param name="createdAt">The creation time of the execution, in UTC.</param>
	/// <param name="traceParent">The trace parent that the run continues, or <see langword="null"/>.</param>
	/// <param name="traceState">The trace state that goes with <paramref name="traceParent"/>, or <see langword="null"/>.</param>
	/// <returns>The create request.</returns>
	public static CreateWorkflowRequest Create(
		WorkflowInstanceId instance, string name, string? version, string? serializedInput, StartWorkflowOptions? options, DateTime createdAt, string? traceParent, string? traceState)
	{
		ArgumentException.ThrowIfNullOrEmpty(instance.ExecutionId, nameof(instance));

		ExecutionStartedRecord started = new()
		{
			EventId = -1,
			Name = name,
			Version = version,
			Input = serializedInput,
			Instance = instance,
			Timestamp = createdAt,
			Tags = options?.Tags,
			ScheduledStartTime = options?.StartAt,
			Deadline = options?.Deadline,
			IsHidden = options?.IsHidden ?? false,
			FairnessKey = options?.FairnessKey,
			TraceParent = traceParent,
			TraceState = traceState,
		};

		return new CreateWorkflowRequest
		{
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId,
			ExecutionCreatedAt = createdAt,
			Name = name,
			Version = version ?? string.Empty,
			StartMessagePayload = WorkflowClient.Envelope(started, instance),
			Tags = options?.Tags,
			ScheduledStartTime = options?.StartAt,
			IsHidden = options?.IsHidden ?? false,
			FairnessKey = options?.FairnessKey,
			DedupeStatuses = options?.ReuseIfStatus is { } reuseIfStatus ? [reuseIfStatus] : [],
		};
	}
}
