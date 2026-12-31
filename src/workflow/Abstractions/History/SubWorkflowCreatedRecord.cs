// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Records that a sub-workflow instance was created.
/// </summary>
public sealed class SubWorkflowCreatedRecord : WorkflowEvent
{
	/// <inheritdoc/>
	public override WorkflowEventType EventType => WorkflowEventType.SubWorkflowCreated;

	/// <summary>Gets the identifier assigned to the new sub-workflow instance.</summary>
	public string? InstanceId { get; init; }

	/// <summary>Gets the sub-workflow's registered name.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the sub-workflow's registered version.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the serialized input the sub-workflow was created with, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the queryable key/value tags attached to the new sub-workflow instance, if any.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether the sub-workflow instance was created hidden.</summary>
	/// <value><see langword="true"/> if the instance was created hidden; otherwise, <see langword="false"/>.</value>
	/// <remarks>
	/// The wire form carries it only when it is <see langword="true"/>, so a record written without it reads as
	/// <see langword="false"/>. Replay does not compare it with what the workflow asks for.
	/// </remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key the sub-workflow instance was created with, or <see langword="null"/> when it has none.</summary>
	/// <remarks>
	/// It is stored and shown in clear text, also when payload encryption is on, so it must hold no personal data or secret. The empty string reads as <see langword="null"/>, which the wire form leaves out. Replay does not
	/// compare it with what the workflow asks for.
	/// </remarks>
	public string? FairnessKey { get; init => field = string.IsNullOrEmpty(value) ? null : value; }
}
