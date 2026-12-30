// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>Workflow steps for long running operations of Azure Resource Manager.</summary>
public interface IAzureOperationSteps
{
	/// <summary>Reads the state of a long running operation once, from the address that the request which started it was answered with.</summary>
	/// <param name="request">The connection and the address.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the request.</param>
	/// <returns>The state. A finished one carries the body of the answer when the request asks for it, with the secrets of the connection taken out.</returns>
	/// <exception cref="StepFailureException">
	/// The connection lists no <c>AllowedSteps</c> or does not admit this step, its <c>Limits:AllowedPathPrefixes</c> name no path or not the one asked for, the address has another origin than the connection, or the service did
	/// not answer with a state.
	/// </exception>
	[Step(Name = "Connections/GetAzureOperation", Version = "V1", Label = "Get an Azure operation",
		Description = "Reads the state of a long running Azure Resource Manager operation.", ConnectionsMarked = true)]
	Task<AzureOperationState> GetAzureOperationV1Async(
		GetAzureOperationRequest request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
