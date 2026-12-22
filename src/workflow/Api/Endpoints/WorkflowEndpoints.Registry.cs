// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>What the task hub's workers are, and what they can run.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>Maps the worker list and the definitions its healthy workers publish.</summary>
	/// <remarks>
	/// Definitions take the create policy: they are what a caller who may start workflows chooses from. The workers
	/// themselves take a policy of their own, since their ids name hosts.
	/// </remarks>
	private static void MapRegistryReads(this RouteGroupBuilder group)
	{
		group.MapGet("/workers", static async Task<Results<Ok<IReadOnlyList<WorkerResponse>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			return await ReadWorkersAsync(store, cancellationToken).ConfigureAwait(false) is { } workers
				? TypedResults.Ok<IReadOnlyList<WorkerResponse>>([.. (await ForCallerAsync(context, taskHub, workers, cancellationToken).ConfigureAwait(false)).Select(WorkerResponse.From)])
				: WorkerRegistryUnavailable();
		})
		.WithName("ListWorkers")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the workers of a task hub, the stale ones included.")
		.RequireAuthorization(WorkflowApiPolicies.WORKERS_READ);

		group.MapGet("/definitions", static async Task<Results<Ok<IReadOnlyList<DefinitionResponse>>, NotFound, ProblemHttpResult>> (
			HttpContext context,
			string taskHub,
			CancellationToken cancellationToken) =>
		{
			if (context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			return await ReadWorkersAsync(store, cancellationToken).ConfigureAwait(false) is { } workers
				? TypedResults.Ok<IReadOnlyList<DefinitionResponse>>(DescribeDefinitions(await ForCallerAsync(context, taskHub, workers, cancellationToken).ConfigureAwait(false)))
				: WorkerRegistryUnavailable();
		})
		.WithName("ListDefinitions")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the workflows and entities that healthy workers of a task hub can run, with their input schemas.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CREATE);
	}

	/// <summary>Cuts what the workers run to the names a restricted caller may see.</summary>
	/// <returns>The workers as they are for an unrestricted caller; otherwise each with only its allowed definitions.</returns>
	/// <remarks>
	/// A worker whose definitions are all cut stays listed, with none: a worker is a host, not a workflow name, and the
	/// list of workers is not the place that says which names exist. Every list built from the workers, the definitions
	/// and the number of workers behind each, is built from the cut ones, so none can count a name the caller may not see.
	/// The reserved entity call name is never allowed to a restricted caller.
	/// </remarks>
	private static async Task<IReadOnlyList<WorkflowWorkerInfo>> ForCallerAsync(
		HttpContext context,
		string taskHub,
		IReadOnlyList<WorkflowWorkerInfo> workers,
		CancellationToken cancellationToken)
		=> await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			? [.. workers.Select(worker => worker with { Definitions = [.. worker.Definitions.Where(definition => WorkflowNamePatterns.IsAllowed(patterns, definition.Name))] })]
			: workers;

	/// <summary>Reads the hub's workers.</summary>
	/// <returns>A task completing with the workers, or <see langword="null"/> when this hub keeps no registry.</returns>
	private static async Task<IReadOnlyList<WorkflowWorkerInfo>?> ReadWorkersAsync(IWorkflowStore store, CancellationToken cancellationToken)
		=> store is IWorkflowWorkerRegistry registry
			? await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false)
			: null;

	/// <summary>Merges what the healthy workers publish, one entry per kind, name and version, ordered by them.</summary>
	/// <remarks>
	/// The input schema is the one the worker that registered last publishes, so that during an upgrade the newer code
	/// speaks. A stale worker's definitions do not count. The built-in entity call workflow is left out, since it cannot
	/// be started as the others can.
	/// </remarks>
	private static List<DefinitionResponse> DescribeDefinitions(IReadOnlyList<WorkflowWorkerInfo> workers)
		=>
		[
			.. workers
				.Where(static worker => !worker.IsStale)
				.OrderByDescending(static worker => worker.RegisteredAt)
				.ThenBy(static worker => worker.WorkerId, StringComparer.Ordinal)
				.SelectMany(static worker => worker.Definitions.Select(definition => (worker.WorkerId, Definition: definition)))
				.Where(static entry => entry.Definition.Kind != WorkflowDefinitionKind.Workflow || !IsEntityCallName(entry.Definition.Name))
				.GroupBy(static entry => (entry.Definition.Kind, entry.Definition.Name, Version: entry.Definition.Version ?? string.Empty))
				.OrderBy(static group => group.Key.Kind)
				.ThenBy(static group => group.Key.Name, StringComparer.Ordinal)
				.ThenBy(static group => group.Key.Version, StringComparer.Ordinal)
				.Select(static group => new DefinitionResponse
				{
					Kind = group.Key.Kind.ToString(),
					Name = group.Key.Name,
					Version = group.Key.Version.Length == 0 ? null : group.Key.Version,
					InputSchema = ParseSchema(group.First().Definition.InputSchema),
					WorkerCount = group.Select(static entry => entry.WorkerId).Distinct(StringComparer.Ordinal).Count(),
				}),
		];

	/// <summary>Reads a stored schema as JSON.</summary>
	/// <returns>The schema, or <see langword="null"/> when there is none or it is not one.</returns>
	private static JsonElement? ParseSchema(string? schema)
	{
		if (!WorkflowWorkerRegistryLimits.IsValidInputSchema(schema))
		{
			return null;
		}

		using JsonDocument document = JsonDocument.Parse(schema);
		return document.RootElement.Clone();
	}

	private static ProblemHttpResult WorkerRegistryUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the worker registry facet.",
			statusCode: StatusCodes.Status501NotImplemented);
}
