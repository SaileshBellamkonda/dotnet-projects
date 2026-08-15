// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine.Command;

/// <summary>
/// Requests that a durable-entity operation be invoked and its reply awaited.
/// </summary>
/// <remarks>
/// Distinct from <see cref="SendEventAction"/>, which is how a <em>signal</em> travels. The separation is what
/// makes changing a signal into a call a detectable non-determinism violation rather than a workflow that waits
/// forever for a reply the recorded history never asked for.
/// </remarks>
public sealed class CallEntityAction : WorkflowAction
{
	/// <summary>Gets the target entity's instance id, in <c>@name@key</c> form.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the operation to invoke.</summary>
	public required string OperationName { get; init; }

	/// <summary>Gets the operation's serialized input, or <see langword="null"/> if it carries none.</summary>
	public string? Input { get; init; }
}
