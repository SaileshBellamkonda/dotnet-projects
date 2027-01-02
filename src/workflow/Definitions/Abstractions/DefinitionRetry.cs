// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Definitions;

/// <summary>How often and how fast a step is tried again.</summary>
public sealed record DefinitionRetry
{
	/// <summary>Gets the number of attempts, the first one included.</summary>
	/// <value>The number of attempts.</value>
	public required int MaxAttempts { get; init; }

	/// <summary>Gets the wait before the second attempt, written as an ISO 8601 duration.</summary>
	/// <value>The wait.</value>
	public required TimeSpan FirstRetryInterval { get; init; }

	/// <summary>Gets the factor by which the wait grows.</summary>
	/// <value>The factor, or <see langword="null"/> for the engine default.</value>
	public double? BackoffCoefficient { get; init; }

	/// <summary>Gets the longest wait between two attempts.</summary>
	/// <value>The wait, or <see langword="null"/>.</value>
	public TimeSpan? MaxRetryInterval { get; init; }

	/// <summary>Gets the time after which no further attempt starts.</summary>
	/// <value>The time, or <see langword="null"/>.</value>
	public TimeSpan? RetryTimeout { get; init; }
}
