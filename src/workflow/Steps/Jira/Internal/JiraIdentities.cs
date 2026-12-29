// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Asks Jira who a connection is, which decides the items whose markers count.</summary>
/// <remarks>
/// Nothing is kept: the secret behind a reference can become the token of another account, and the markers that count are then those of that
/// account.
/// </remarks>
internal static class JiraIdentities
{
	/// <summary>Gives the account id of the user of the connection of a call.</summary>
	/// <param name="client">Sends the request.</param>
	/// <param name="call">The step and its connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the account id.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira does not say who it is.</exception>
	public static async Task<string> GetAsync(JiraClient client, JiraCall call, CancellationToken cancellationToken)
	{
		string needed = $"{call.Step} through the connection '{call.Connection}' could not ask Jira who it is, which an idempotency key needs. ";
		try
		{
			JiraReply<JiraUserReply> reply = await client
				.GetAsync(call, "rest/api/3/myself", JiraJsonContext.Default.JiraUserReply, cancellationToken)
				.ConfigureAwait(false);
			return reply.Body.AccountId is { Length: > 0 } account ? account : throw JiraClient.NoResult(call);
		}
		catch (StepFailureException exception)
		{
			// The details keep the delay of a refusal for the rate
			throw new StepFailureException(needed + exception.Message, exception.FailureDetails);
		}
	}
}
