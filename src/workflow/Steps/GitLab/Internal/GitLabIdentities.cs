// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Asks GitLab who a connection is, which decides the items whose markers count.</summary>
/// <remarks>
/// Every kind of access token answers <c>GET /user</c>, a project or group token with the user that GitLab made for it. Nothing is kept: the secret
/// behind a reference can become the token of another user, and the markers that count are then those of that user.
/// </remarks>
internal static class GitLabIdentities
{
	/// <summary>Gives the id of the user of the connection of a call.</summary>
	/// <param name="client">Sends the request.</param>
	/// <param name="call">The step and its connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the id.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab does not say who it is.</exception>
	public static async Task<long> GetAsync(GitLabClient client, GitLabCall call, CancellationToken cancellationToken)
	{
		string needed = $"{call.Step} through the connection '{call.Connection}' could not ask GitLab who it is, which an idempotency key needs. ";
		try
		{
			GitLabReply<GitLabUserReply> reply = await client.GetAsync(call, "user", GitLabJsonContext.Default.GitLabUserReply, cancellationToken)
				.ConfigureAwait(false);
			return reply.Body.Id > 0 ? reply.Body.Id : throw GitLabClient.NoResult(call);
		}
		catch (StepFailureException exception)
		{
			// The details keep the delay of a refusal for the rate
			throw new StepFailureException(needed + exception.Message, exception.FailureDetails);
		}
	}
}
