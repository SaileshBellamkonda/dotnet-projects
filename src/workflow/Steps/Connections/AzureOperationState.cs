// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>The state of a long running Azure operation.</summary>
public sealed record AzureOperationState : BaseResult
{
	/// <summary>Gets <c>InProgress</c>, <c>Succeeded</c>, <c>Failed</c> or <c>Canceled</c>.</summary>
	public required string Status { get; init; }

	/// <summary>Gets the code and message of the error of a failed operation, or <see langword="null"/>.</summary>
	public string? Error { get; init; }

	/// <summary>Gets the body of the answer of a finished operation, or <see langword="null"/>, also when it was not asked for.</summary>
	public string? Body { get; init; }

	/// <summary>Gets a value indicating whether <see cref="Body"/> was cut.</summary>
	public bool Truncated { get; init; }

	/// <summary>Gets how long the service asked to wait before the next read, or <see langword="null"/>.</summary>
	public TimeSpan? RetryAfter { get; init; }
}
