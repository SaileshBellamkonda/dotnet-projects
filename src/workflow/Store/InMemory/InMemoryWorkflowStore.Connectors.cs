// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The connectors published to the hub.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowConnectorPublishingStore
{
	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	public async Task<WorkflowConnectorVersion?> GetConnectorAsync(string name, int version, string? knownSha256 = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		return await ExecuteAsync((hub, _) =>
		{
			if (!hub.Connectors.TryGetValue((name, version), out InMemoryConnector? connector))
			{
				return null;
			}

			return string.Equals(connector.Published.Sha256, knownSha256, StringComparison.Ordinal)
				? connector.Published with { Document = null }
				: connector.Published;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<WorkflowConnectorVersion>> ListConnectorsAsync(CancellationToken cancellationToken = default)
		=> await ExecuteAsync<IReadOnlyList<WorkflowConnectorVersion>>((hub, _) =>
			[.. hub.Connectors.Values
				.Select(connector => connector.Published with { Document = null })
				.OrderBy(published => published.Name, StringComparer.Ordinal)
				.ThenBy(published => published.Version)], cancellationToken).ConfigureAwait(false);

	/// <inheritdoc />
	/// <exception cref="ArgumentNullException"><paramref name="publication"/> is <see langword="null"/>.</exception>
	public async Task<WorkflowConnectorVersion> PublishConnectorAsync(WorkflowConnectorPublication publication, string? actor, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(publication);
		if (WorkflowConnectorLimits.Validate(publication) is { } problem)
		{
			throw new ArgumentException(problem, nameof(publication));
		}

		string sha256 = WorkflowConnectorVersion.ComputeSha256(publication.Document);

		return await ExecuteAsync((hub, now) =>
		{
			if (hub.Connectors.ContainsKey((publication.Name, publication.Version)))
			{
				throw new WorkflowConnectorAlreadyExistsException("The task hub already holds this version of the connector.");
			}

			CheckConnectorLimits(hub, publication);
			WorkflowConnectorVersion published = new()
			{
				Name = publication.Name,
				Version = publication.Version,
				Status = WorkflowConnectorStatus.Active,
				Sha256 = sha256,
				Document = publication.Document,
				CreatedAt = now,
				CreatedBy = Named(actor),
				UpdatedAt = now,
				UpdatedBy = Named(actor),
			};
			hub.Connectors.Add((publication.Name, publication.Version), new InMemoryConnector(published, publication.StepCount, publication.SchemaBytes));
			return published with { Document = null };
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	public async Task<WorkflowConnectorVersion?> SetConnectorStatusAsync(string name, int version, WorkflowConnectorStatus status, string? actor, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		if (!Enum.IsDefined(status))
		{
			throw new ArgumentOutOfRangeException(nameof(status), status, "The status is not a connector status.");
		}

		return await ExecuteAsync((hub, now) =>
		{
			if (!hub.Connectors.TryGetValue((name, version), out InMemoryConnector? connector))
			{
				return null;
			}

			WorkflowConnectorVersion published = connector.Published;
			// The statuses are declared in the order in which a version passes through them.
			if (status < published.Status)
			{
				throw new WorkflowConnectorStatusConflictException("The status of a connector version does not move back.");
			}

			if (status > published.Status)
			{
				published = published with { Status = status, UpdatedAt = now, UpdatedBy = Named(actor) };
				hub.Connectors[(name, version)] = connector with { Published = published };
			}

			return published with { Document = null };
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Refuses a version that the hub has no room for.</summary>
	private static void CheckConnectorLimits(InMemoryHub hub, WorkflowConnectorPublication publication)
	{
		if (hub.Connectors.Count >= WorkflowConnectorLimits.MAX_VERSIONS_PER_HUB)
		{
			throw new WorkflowConnectorLimitExceededException($"The task hub holds the most connector versions it may, which is {WorkflowConnectorLimits.MAX_VERSIONS_PER_HUB}.");
		}

		long steps = publication.StepCount;
		long schemaBytes = publication.SchemaBytes;
		foreach (InMemoryConnector connector in hub.Connectors.Values)
		{
			if (connector.Published.Status == WorkflowConnectorStatus.Active)
			{
				steps += connector.StepCount;
				schemaBytes += connector.SchemaBytes;
			}
		}

		if (steps > publication.MaxActiveSteps || schemaBytes > publication.MaxActiveSchemaBytes)
		{
			throw new WorkflowConnectorLimitExceededException("The active connector versions of the task hub would have more steps or schema bytes than a worker can publish.");
		}
	}
}
