// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that a sub-workflow instance be created.
/// </summary>
public sealed class CreateSubWorkflowAction : WorkflowAction
{
	/// <summary>Gets the sub-workflow's registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the sub-workflow's registered version.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the identifier assigned to the new sub-workflow instance.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the sub-workflow's serialized input, or <see langword="null"/> if none was supplied.</summary>
	public string? Input { get; init; }

	/// <summary>Gets the queryable key/value tags to attach to the sub-workflow instance, if any.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets a value indicating whether the sub-workflow instance is to be created hidden.</summary>
	/// <value><see langword="true"/> to create the instance hidden; otherwise, <see langword="false"/>.</value>
	public bool IsHidden { get; init; }
}
