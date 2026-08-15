// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The envelope carrying one <see cref="History.WorkflowEvent"/> between the dispatcher and the storage provider —
/// what a checkpoint enqueues as a message.
/// </summary>
public sealed record WorkflowMessage
{
	/// <summary>Gets the history event this message carries.</summary>
	public required WorkflowEvent Event { get; init; }

	/// <summary>Gets the workflow instance this message targets.</summary>
	/// <remarks>
	/// The <c>[JsonPropertyName]</c> pin reproduces the wire goldens' <c>orchestrationInstance</c> field name
	/// (see <c>test/workflow/Goldens/WorkflowMessage.json</c>).
	/// </remarks>
	[JsonPropertyName("orchestrationInstance")]
	public required WorkflowInstanceId Instance { get; init; }

	/// <summary>Gets the message's position within its storage provider's delivery ordering, where applicable.</summary>
	public long SequenceNumber { get; init; }
}
