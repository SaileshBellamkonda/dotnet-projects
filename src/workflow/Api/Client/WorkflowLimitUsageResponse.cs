// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>What runs and waits under one limit, for one of its keys.</summary>
public sealed record WorkflowLimitUsageResponse
{
	/// <summary>Gets the name of the limit.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the key of the limit, or <see langword="null"/> for steps without one.</summary>
	public string? Key { get; init; }

	/// <summary>Gets a value that indicates whether the hub defines the limit; steps of an undefined one wait.</summary>
	public required bool IsDefined { get; init; }

	/// <summary>Gets how many steps run.</summary>
	public int Running { get; init; }

	/// <summary>Gets how many steps wait.</summary>
	public int Waiting { get; init; }

	/// <summary>Gets when the oldest waiting step was queued, in UTC, or <see langword="null"/> when none waits.</summary>
	public DateTime? OldestWaitingAt { get; init; }
}
