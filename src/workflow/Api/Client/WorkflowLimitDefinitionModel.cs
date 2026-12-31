// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>A limit that steps name: how many of them may run at once, and how often they may start.</summary>
/// <remarks>The permits and the period of a rate are given together or not at all.</remarks>
public sealed record WorkflowLimitDefinitionModel
{
	/// <summary>Gets the name that steps give.</summary>
	public required string Name { get; init; }

	/// <summary>Gets how many steps may run at once for each key, or <see langword="null"/> for no cap.</summary>
	public int? MaxConcurrent { get; init; }

	/// <summary>Gets how many steps may start in <see cref="RatePeriod"/>, or <see langword="null"/> for no rate.</summary>
	public int? RatePermits { get; init; }

	/// <summary>Gets the period of the rate, or <see langword="null"/> for no rate.</summary>
	public TimeSpan? RatePeriod { get; init; }

	/// <summary>Gets how many starts the rate allows at once; at least 1, which is the default.</summary>
	public int Burst { get; init; } = 1;
}
