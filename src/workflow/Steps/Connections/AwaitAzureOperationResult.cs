// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>How a long running Azure operation ended.</summary>
public sealed record AwaitAzureOperationResult : BaseResult
{
	/// <summary>Gets <c>Succeeded</c>, <c>Failed</c> or <c>Canceled</c>.</summary>
	public required string Status { get; init; }

	/// <summary>Gets the code and message of the error of a failed operation, or <see langword="null"/>.</summary>
	public string? Error { get; init; }

	/// <summary>Gets the body of the last answer, or <see langword="null"/>, also when <c>IncludeBody</c> was not set.</summary>
	public string? Body { get; init; }

	/// <summary>Gets a value indicating whether <see cref="Body"/> was cut.</summary>
	public bool Truncated { get; init; }
}
