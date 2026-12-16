// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>One item of an events stream: the reader has to read again, or one instance changed.</summary>
/// <remarks>
/// A signal, not data: it names the instance and the execution and carries no history. A reader reads what it shows after
/// it, the history after the sequence number it last saw being contiguous. Signals may be combined or dropped, and a
/// <see cref="WorkflowLiveEventKind.Resync"/> says so, so a reader that reads the instance when the first one arrives and
/// applies what follows misses nothing. It reads on a timer as well for what the server never signals: log entries, the
/// removal of an instance, a lease that ran out.
/// </remarks>
public sealed record WorkflowLiveEvent
{
	/// <summary>Gets what the item says.</summary>
	public required WorkflowLiveEventKind Kind { get; init; }

	/// <summary>Gets the instance that changed, or an empty string for <see cref="WorkflowLiveEventKind.Resync"/>.</summary>
	public string InstanceId { get; init; } = string.Empty;

	/// <summary>Gets the execution of the instance the change belongs to, or an empty string for <see cref="WorkflowLiveEventKind.Resync"/>.</summary>
	public string ExecutionId { get; init; } = string.Empty;

	/// <summary>Gets what happened, as one of <see cref="WorkflowChangeKindNames"/>, or an empty string for <see cref="WorkflowLiveEventKind.Resync"/>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>: a kind a newer server adds must not break a reader. It is a hint about which read to repeat, never a description.</remarks>
	public string ChangeKind { get; init; } = string.Empty;
}
