// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Asks Azure DevOps who a connection is, which decides the items whose markers count.</summary>
/// <remarks>
/// The data of a connection names the signed in identity, for a personal access token and for a service principal alike. Nothing is kept: the secret
/// behind a reference can become the credential of another identity, and the markers that count are then those of that identity.
/// </remarks>
internal static class AzureDevOpsIdentities
{
	/// <summary>Gives the id of the identity of the connection of a call.</summary>
	/// <param name="client">Sends the request.</param>
	/// <param name="call">The step and its connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the id.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps does not say who it is.</exception>
	public static async Task<Guid> GetAsync(AzureDevOpsClient client, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		string needed = $"{call.Step} through the connection '{call.Connection}' could not ask Azure DevOps who it is, which an idempotency key needs. ";
		try
		{
			AzureDevOpsReply<AzureDevOpsConnectionDataReply> reply = await client.GetAsync(
				call, AzureDevOpsPaths.Versioned("_apis/connectionData", AzureDevOpsApiVersions.CONNECTION_DATA),
				AzureDevOpsJsonContext.Default.AzureDevOpsConnectionDataReply, cancellationToken).ConfigureAwait(false);
			return Guid.TryParse(reply.Body.AuthenticatedUser?.Id, out Guid id) && id != Guid.Empty
				? id
				: throw AzureDevOpsClient.NoResult(call);
		}
		catch (StepFailureException exception)
		{
			// The details keep the delay of a refusal for the rate
			throw new StepFailureException(needed + exception.Message, exception.FailureDetails);
		}
	}
}
