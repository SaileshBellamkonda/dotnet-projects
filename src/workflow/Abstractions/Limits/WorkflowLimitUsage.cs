// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Limits;

/// <summary>
/// The steps one key of a limit has at the moment of the read.
/// </summary>
public sealed record WorkflowLimitUsage
{
	/// <summary>Gets the name of the limit.</summary>
	/// <value>The name the steps gave, whether or not it is defined.</value>
	public required string Name { get; init; }

	/// <summary>Gets the key the steps are counted by.</summary>
	/// <value>The key, or <see langword="null"/> for the steps that name none.</value>
	public string? Key { get; init; }

	/// <summary>Gets a value indicating whether the hub has a definition of this name.</summary>
	/// <value><see langword="false"/> when the steps of the name wait because the limit is undefined.</value>
	public required bool IsDefined { get; init; }

	/// <summary>Gets how many steps are admitted, whether or not a worker holds them yet.</summary>
	/// <value>Zero or more.</value>
	public int Running { get; init; }

	/// <summary>Gets how many steps wait to be admitted.</summary>
	/// <value>Zero or more.</value>
	public int Waiting { get; init; }

	/// <summary>Gets when the oldest waiting step was queued.</summary>
	/// <value>A UTC instant, or <see langword="null"/> when none waits.</value>
	public DateTime? OldestWaitingAt { get; init; }
}
