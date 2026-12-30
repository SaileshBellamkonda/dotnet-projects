// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>Which operation <see cref="IAzureOperationSteps"/> reads.</summary>
public sealed record GetAzureOperationRequest : BaseInput
{
	/// <summary>Gets the name of the connection that reaches Azure Resource Manager. It has to list the step in <c>AllowedSteps</c>.</summary>
	[ConnectionName("http")]
	public required string ConnectionName { get; init; }

	/// <summary>Gets the absolute address of the operation, on the origin of the connection. It is kept in the history.</summary>
	[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The header is passed on as text and checked by the step.")]
	public required string OperationUrl { get; init; }

	/// <summary>Gets a value indicating whether the address came from the <c>Location</c> header and not from <c>Azure-AsyncOperation</c>.</summary>
	public bool FromLocation { get; init; }
}
