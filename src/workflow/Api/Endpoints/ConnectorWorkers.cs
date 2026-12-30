// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Workflow.Store;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>What the live workers of a hub say about published connectors.</summary>
/// <remarks>
/// A worker that runs published connectors registers the connector test workflow, under its service key. A worker that
/// publishes no registry is not seen here.
/// </remarks>
internal sealed class ConnectorWorkers
{
	private readonly string? _key;

	private ConnectorWorkers(bool hasRegistry, IReadOnlyList<WorkflowWorkerInfo> live)
	{
		HasRegistry = hasRegistry;
		Live = live;
		List<string?> keys = [];
		foreach (WorkflowWorkerInfo worker in live)
		{
			(bool capable, string? key) = TestKey(worker);
			if (!capable)
			{
				AllCapable = false;
			}
			else if (!keys.Contains(key, StringComparer.Ordinal))
			{
				keys.Add(key);
			}
		}

		KeyCount = keys.Count;
		_key = keys.Count == 1 ? keys[0] : null;
	}

	/// <summary>Gets whether the store keeps a worker registry.</summary>
	public bool HasRegistry { get; }

	/// <summary>Gets the workers that have not gone silent.</summary>
	public IReadOnlyList<WorkflowWorkerInfo> Live { get; }

	/// <summary>Gets whether every live worker runs published connectors.</summary>
	public bool AllCapable { get; } = true;

	/// <summary>Gets how many different service keys the live workers that run connectors show.</summary>
	public int KeyCount { get; }

	/// <summary>Gets whether the service key of the hub is known: the live workers that run connectors show exactly one, which may be none at all.</summary>
	public bool KeyKnown => KeyCount == 1;

	public static async Task<ConnectorWorkers> ReadAsync(IWorkflowStore store, CancellationToken cancellationToken)
		=> store is IWorkflowWorkerRegistry registry
			&& await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false) is { } workers
				? new ConnectorWorkers(hasRegistry: true, [.. workers.Where(static worker => !worker.IsStale)])
				: new ConnectorWorkers(hasRegistry: false, []);

	/// <summary>Puts the service key in front of a step or workflow name, when it is known and the hub has one.</summary>
	public string Keyed(string name) => _key is null ? name : $"{_key}/{name}";

	/// <summary>Whether a caller with these patterns may use every one of the names, with the hub's key. False while the key is unknown.</summary>
	public bool Allows(IReadOnlyList<string> patterns, IReadOnlyList<string> names)
		=> KeyKnown && names.Count > 0 && names.All(name => WorkflowNamePatterns.IsAllowed(patterns, Keyed(name)));

	/// <summary>The most steps, and schema bytes, that one live worker registers under names that are not published step names.</summary>
	public (int Steps, int SchemaBytes) OtherSteps()
	{
		long mostSteps = 0;
		long mostBytes = 0;
		foreach (WorkflowWorkerInfo worker in Live)
		{
			List<WorkflowStepDescriptor> others = [.. worker.Steps.Where(static step => !WorkflowPublishedSteps.IsPublished(step.Name))];
			mostSteps = Math.Max(mostSteps, others.Count);
			mostBytes = Math.Max(mostBytes, others.Sum(static step =>
				(long)Encoding.UTF8.GetByteCount(step.InputSchema ?? string.Empty) + Encoding.UTF8.GetByteCount(step.OutputSchema ?? string.Empty)));
		}

		return ((int)Math.Min(mostSteps, int.MaxValue), (int)Math.Min(mostBytes, int.MaxValue));
	}

	private static (bool Capable, string? Key) TestKey(WorkflowWorkerInfo worker)
	{
		foreach (WorkflowDefinitionDescriptor definition in worker.Definitions)
		{
			if (definition.Kind != WorkflowDefinitionKind.Workflow
				|| !string.Equals(definition.Version, WorkflowPublishedSteps.TEST_WORKFLOW_VERSION, StringComparison.Ordinal))
			{
				continue;
			}

			if (string.Equals(definition.Name, WorkflowPublishedSteps.TEST_WORKFLOW_NAME, StringComparison.Ordinal))
			{
				return (true, null);
			}

			const string SUFFIX = "/" + WorkflowPublishedSteps.TEST_WORKFLOW_NAME;
			if (definition.Name.Length > SUFFIX.Length && definition.Name.EndsWith(SUFFIX, StringComparison.Ordinal))
			{
				return (true, definition.Name[..^SUFFIX.Length]);
			}
		}

		return (false, null);
	}
}
