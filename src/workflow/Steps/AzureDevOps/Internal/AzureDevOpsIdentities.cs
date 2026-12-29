// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Asks Azure DevOps once for each connection who it is, which decides the items whose markers count.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <remarks>
/// The data of a connection names the signed in identity, for a personal access token and for a service principal alike. A connection whose
/// settings change is asked again; a secret that changes behind the same reference is not seen until the host starts again.
/// </remarks>
internal sealed class AzureDevOpsIdentities(IConnectionSource source)
{
	private readonly ConcurrentDictionary<string, Guid> _known = new(StringComparer.Ordinal);

	/// <summary>Gives the id of the identity of the connection of a call.</summary>
	/// <param name="client">Sends the request.</param>
	/// <param name="call">The step and its connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the id.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps does not say who it is.</exception>
	public async Task<Guid> GetAsync(AzureDevOpsClient client, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		string needed = $"{call.Step} through the connection '{call.Connection}' could not ask Azure DevOps who it is, which an idempotency key needs. ";
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			string key = Fingerprint(connection);
			if (_known.TryGetValue(key, out Guid known))
			{
				return known;
			}

			AzureDevOpsReply<AzureDevOpsConnectionDataReply> reply = await client.GetAsync(
				call, AzureDevOpsPaths.Versioned("_apis/connectionData", AzureDevOpsApiVersions.CONNECTION_DATA),
				AzureDevOpsJsonContext.Default.AzureDevOpsConnectionDataReply, cancellationToken).ConfigureAwait(false);
			return Guid.TryParse(reply.Body.AuthenticatedUser?.Id, out Guid id) && id != Guid.Empty
				? _known.GetOrAdd(key, id)
				: throw AzureDevOpsClient.NoResult(call);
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
