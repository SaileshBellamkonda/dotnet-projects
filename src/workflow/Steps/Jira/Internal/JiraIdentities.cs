// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Asks Jira once for each connection who it is, which decides the items whose markers count.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <remarks>
/// A connection whose settings change is asked again; a secret that changes behind the same reference is not seen until the host starts again.
/// </remarks>
internal sealed class JiraIdentities(IConnectionSource source)
{
	private readonly ConcurrentDictionary<string, string> _known = new(StringComparer.Ordinal);

	/// <summary>Gives the account id of the user of the connection of a call.</summary>
	/// <param name="client">Sends the request.</param>
	/// <param name="call">The step and its connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the account id.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira does not say who it is.</exception>
	public async Task<string> GetAsync(JiraClient client, JiraCall call, CancellationToken cancellationToken)
	{
		string needed = $"{call.Step} through the connection '{call.Connection}' could not ask Jira who it is, which an idempotency key needs. ";
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			string key = Fingerprint(connection);
			if (_known.TryGetValue(key, out string? known))
			{
				return known;
			}

			JiraReply<JiraUserReply> reply = await client
				.GetAsync(call, "rest/api/3/myself", JiraJsonContext.Default.JiraUserReply, cancellationToken)
				.ConfigureAwait(false);
			return reply.Body.AccountId is { Length: > 0 } account ? _known.GetOrAdd(key, account) : throw JiraClient.NoResult(call);
		}
		catch (StepFailureException exception)
		{
			// The details keep the delay of a refusal for the rate
			throw new StepFailureException(needed + exception.Message, exception.FailureDetails);
		}
		catch (ConnectionException exception)
		{
			throw new StepFailureException(needed + exception.Message, exception);
		}
	}

	// A hash, so that no second copy of a setting that is a secret stays in memory
	private static string Fingerprint(ConnectionDefinition connection)
	{
		StringBuilder text = new();
		foreach (string part in connection.Settings
			.OrderBy(static setting => setting.Key, StringComparer.OrdinalIgnoreCase)
			.SelectMany(static setting => (string[])[setting.Key, setting.Value])
			.Prepend(connection.Name))
		{
			// Each part is preceded by its length, so that no two sets of parts read alike
			_ = text.Append(CultureInfo.InvariantCulture, $"{part.Length}:{part}");
		}

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}
}
