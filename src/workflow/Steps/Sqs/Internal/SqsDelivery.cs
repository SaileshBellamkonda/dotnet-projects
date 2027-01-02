// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon.SQS.Model;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>A received message and what settles it.</summary>
/// <remarks>Not a record: the text of a record would hold the headers.</remarks>
internal sealed class SqsDelivery
{
	/// <summary>Gets the handle of this receive, which a change of visibility and a delete take.</summary>
	public required string ReceiptHandle { get; init; }

	/// <summary>Gets the id the service gave the message.</summary>
	public required string ServiceMessageId { get; init; }

	/// <summary>Gets the body as it was received.</summary>
	public required string Body { get; init; }

	/// <summary>Gets the message attributes as they were received, the binary ones among them.</summary>
	public required IReadOnlyDictionary<string, MessageAttributeValue> Attributes { get; init; }

	/// <summary>Gets the message group, or <see langword="null"/> when the message has none.</summary>
	public string? GroupId { get; init; }

	/// <summary>Gets what the trigger processor is given.</summary>
	public required WorkflowTriggerMessage Message { get; init; }
}
