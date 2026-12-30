// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>A received message and what settles it.</summary>
/// <remarks>Not a record: the text of a record would hold the headers.</remarks>
internal sealed class SqsDelivery
{
	/// <summary>Gets the handle of this receive, which a change of visibility and a delete take.</summary>
	public required string ReceiptHandle { get; init; }

	/// <summary>Gets what the trigger processor is given.</summary>
	public required WorkflowTriggerMessage Message { get; init; }
}
