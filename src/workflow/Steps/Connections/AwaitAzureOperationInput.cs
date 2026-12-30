// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>The input of the workflow that waits for a long running Azure operation.</summary>
/// <remarks>Give the headers of the answer that started the operation: <see cref="AzureAsyncOperation"/> is followed when set, else <see cref="Location"/>.</remarks>
public sealed record AwaitAzureOperationInput : BaseInput
{
	/// <summary>Gets the name of the connection that reaches Azure Resource Manager. It has to list <c>Connections/GetAzureOperation</c> in <c>AllowedSteps</c>.</summary>
	[ConnectionName("http")]
	public required string ConnectionName { get; init; }

	/// <summary>Gets the value of the <c>Azure-AsyncOperation</c> header.</summary>
	public string? AzureAsyncOperation { get; init; }

	/// <summary>Gets the value of the <c>Location</c> header.</summary>
	public string? Location { get; init; }

	/// <summary>Gets the value of the <c>Retry-After</c> header in seconds: the wait before the first read.</summary>
	public int? RetryAfterSeconds { get; init; }

	/// <summary>Gets the first wait between two reads when the service asks for none; 10 seconds without a value.</summary>
	public TimeSpan? Interval { get; init; }

	/// <summary>Gets the longest wait between two reads; 1 minute without a value.</summary>
	public TimeSpan? MaxInterval { get; init; }

	/// <summary>Gets how long to wait for the operation; 1 hour without a value.</summary>
	public TimeSpan? Timeout { get; init; }

	/// <summary>Gets the most reads; 500 without a value.</summary>
	public int? MaxAttempts { get; init; }
}
