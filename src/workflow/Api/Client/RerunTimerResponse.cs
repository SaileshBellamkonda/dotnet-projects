// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A timer that would be set again.</summary>
public sealed record RerunTimerResponse
{
	/// <summary>Gets the timer's identifier: the event id of the history record that created it.</summary>
	public required int TimerId { get; init; }

	/// <summary>Gets the name of the event whose receive this timer limits, or <see langword="null"/> for any other timer.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets a value indicating whether this timer is the execution deadline.</summary>
	public required bool IsExecutionDeadline { get; init; }

	/// <summary>Gets the instant the execution deadline keeps, or <see langword="null"/> for any other timer.</summary>
	/// <remarks>Another timer is set for the time it had left when the picked task was asked for, counted from when the request is applied.</remarks>
	public DateTimeOffset? FireAt { get; init; }
}
