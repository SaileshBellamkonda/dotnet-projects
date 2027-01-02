// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Rest.Internal;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Rest.Published;

/// <summary>Describes the operations of the active versions of a hub for the step catalogue of its worker.</summary>
/// <remarks>The worker asks at each heartbeat, one call at a time. A store error leaves the call, so that the worker keeps the list it has.</remarks>
internal sealed class RestPublishedCatalog(RestPublishedConnectors connectors, string prefix)
{
	// What the versions of the last listing gave, so that a document is read once per hash and a refused one is reported once.
	private Dictionary<(string Name, int Version, string Sha256), IReadOnlyList<WorkflowStepDescriptor>> _described = [];

	public async Task<IReadOnlyList<WorkflowStepDescriptor>> ListAsync(IWorkflowStore store, ILogger logger, CancellationToken cancellationToken)
	{
		if (store is not IWorkflowConnectorStore reader)
		{
			return [];
		}

		Dictionary<(string Name, int Version, string Sha256), IReadOnlyList<WorkflowStepDescriptor>> described = [];
		List<WorkflowStepDescriptor> steps = [];
		foreach (WorkflowConnectorVersion row in await reader.ListConnectorsAsync(cancellationToken).ConfigureAwait(false))
		{
			if (row.Status != WorkflowConnectorStatus.Active)
			{
				continue;
			}

			(string, int, string) key = (row.Name, row.Version, row.Sha256);
			if (!_described.TryGetValue(key, out IReadOnlyList<WorkflowStepDescriptor>? known))
			{
				RestPublishedVersion found = await connectors.LoadAsync(store, row.Name, row.Version, cancellationToken).ConfigureAwait(false);
				if (found.Definition is null)
				{
					// A version without a definition always has a refusal.
					RestPublishedLog.VersionNotListed(logger, row.Name, row.Version, found.Refusal!);

					// Anything but a refused document may be different at the next heartbeat.
					if (!found.Permanent)
					{
						continue;
					}
				}

				known = found.Definition is { } definition ? Describe(definition, logger) : [];
			}

			// Kept at once, so that a listing cancelled part way is continued by the next one and not started over.
			_described[key] = known;
			described[key] = known;
			steps.AddRange(known);
		}

		_described = described;
		return steps;
	}

	private List<WorkflowStepDescriptor> Describe(RestConnectorDefinition definition, ILogger logger)
	{
		List<WorkflowStepDescriptor> steps = [];
		foreach ((string name, RestOperationDefinition operation) in definition.Operations)
		{
			WorkflowStepDescriptor step = RestStepCatalog.Descriptor(definition, $"{prefix}{definition.Name}/{name}", operation);
			if (RestStepCatalog.Fits(step))
			{
				steps.Add(step);
			}
			else
			{
				RestPublishedLog.StepNotListed(logger, definition.Name, definition.Version, name);
			}
		}

		return steps;
	}
}

/// <summary>The catalogue as the source of one reading, over the store resolved for it.</summary>
internal sealed class RestPublishedCatalogSource(RestPublishedCatalog catalog, IWorkflowStore store, ILogger logger) : IWorkflowStepCatalogSource
{
	public Task<IReadOnlyList<WorkflowStepDescriptor>> ListStepsAsync(CancellationToken cancellationToken = default)
		=> catalog.ListAsync(store, logger, cancellationToken);
}
