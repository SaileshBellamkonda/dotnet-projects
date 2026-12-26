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
	private const string STEP_KIND = "Step";

	/// <summary>Maps the worker list and the definitions and steps its healthy workers publish.</summary>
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
			bool? includeSteps,
			CancellationToken cancellationToken) =>
		{
			if (context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not { } store)
			{
				return TypedResults.NotFound();
			}

			if (await ReadWorkersAsync(store, cancellationToken).ConfigureAwait(false) is not { } workers)
			{
				return WorkerRegistryUnavailable();
			}

			IReadOnlyList<WorkflowWorkerInfo> allowed = await ForCallerAsync(context, taskHub, workers, cancellationToken).ConfigureAwait(false);
			return TypedResults.Ok<IReadOnlyList<DefinitionResponse>>(includeSteps == true
				? [.. DescribeDefinitions(allowed), .. DescribeSteps(allowed)]
				: DescribeDefinitions(allowed));
		})
		.WithName("ListDefinitions")
		.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
		.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
		.WithSummary("Lists the workflows and entities that healthy workers of a task hub can run, with their schemas, and their steps when asked.")
		.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_CREATE);
	}

	/// <summary>Cuts what the workers run to the names a restricted caller may see.</summary>
	/// <returns>The workers as they are for an unrestricted caller; otherwise each with only its allowed definitions and steps.</returns>
	/// <remarks>
	/// A worker whose definitions are all cut stays listed, with none: a worker is a host, not a workflow name, and the
	/// list of workers is not the place that says which names exist. Every list built from the workers, the definitions
	/// and the number of workers behind each, is built from the cut ones, so none can count a name the caller may not see.
	/// The reserved entity call and event relay names are never allowed to a restricted caller.
	/// </remarks>
	private static async Task<IReadOnlyList<WorkflowWorkerInfo>> ForCallerAsync(
		HttpContext context,
		string taskHub,
		IReadOnlyList<WorkflowWorkerInfo> workers,
		CancellationToken cancellationToken)
		=> await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
			?
			[
				.. workers.Select(worker => worker with
				{
					Definitions = [.. worker.Definitions.Where(definition => WorkflowNamePatterns.IsAllowed(patterns, definition.Name))],
					Steps = [.. worker.Steps.Where(step => WorkflowNamePatterns.IsAllowed(patterns, step.Name))],
				}),
			]
			: workers;

	/// <summary>Reads the hub's workers.</summary>
	/// <returns>A task completing with the workers, or <see langword="null"/> when this hub keeps no registry.</returns>
	private static async Task<IReadOnlyList<WorkflowWorkerInfo>?> ReadWorkersAsync(IWorkflowStore store, CancellationToken cancellationToken)
		=> store is IWorkflowWorkerRegistry registry
			? await registry.ListWorkersAsync(cancellationToken).ConfigureAwait(false)
			: null;

	/// <summary>Gets the workers that count, the one that registered last first.</summary>
	/// <remarks>What that one says about a name stands, so that during an upgrade the newer code speaks.</remarks>
	private static IEnumerable<WorkflowWorkerInfo> Healthy(IReadOnlyList<WorkflowWorkerInfo> workers)
		=> workers
			.Where(static worker => !worker.IsStale)
			.OrderByDescending(static worker => worker.RegisteredAt)
			.ThenBy(static worker => worker.WorkerId, StringComparer.Ordinal);

	/// <summary>Merges what the healthy workers publish, one entry per kind, name and version, ordered by them.</summary>
	/// <remarks>The built-in entity call and event relay workflows are left out, since neither can be started as the others can.</remarks>
	private static List<DefinitionResponse> DescribeDefinitions(IReadOnlyList<WorkflowWorkerInfo> workers)
		=>
		[
			.. Healthy(workers)
				.SelectMany(static worker => worker.Definitions.Select(definition => (worker.WorkerId, Definition: definition)))
				.Where(static entry => entry.Definition.Kind != WorkflowDefinitionKind.Workflow
					|| !(IsEntityCallName(entry.Definition.Name) || IsEventRelayName(entry.Definition.Name)))
				.GroupBy(static entry => (entry.Definition.Kind, entry.Definition.Name, Version: entry.Definition.Version ?? string.Empty))
				.OrderBy(static group => group.Key.Kind)
				.ThenBy(static group => group.Key.Name, StringComparer.Ordinal)
				.ThenBy(static group => group.Key.Version, StringComparer.Ordinal)
				.Select(static group =>
				{
					WorkflowDefinitionDescriptor newest = group.First().Definition;
					return new DefinitionResponse
					{
						Kind = group.Key.Kind.ToString(),
						Name = group.Key.Name,
						Version = group.Key.Version.Length == 0 ? null : group.Key.Version,
						InputSchema = ParseSchema(newest.InputSchema),
						OutputSchema = ParseSchema(newest.OutputSchema),
						Label = newest.Label,
						Description = newest.Description,
						WorkerCount = group.Select(static entry => entry.WorkerId).Distinct(StringComparer.Ordinal).Count(),
					};
				}),
		];

	/// <summary>Merges the steps of the healthy workers, one entry per name and version, ordered by them.</summary>
	private static IEnumerable<DefinitionResponse> DescribeSteps(IReadOnlyList<WorkflowWorkerInfo> workers)
		=> Healthy(workers)
			.SelectMany(static worker => worker.Steps.Select(step => (worker.WorkerId, Step: step)))
			.GroupBy(static entry => (entry.Step.Name, entry.Step.Version))
			.OrderBy(static group => group.Key.Name, StringComparer.Ordinal)
			.ThenBy(static group => group.Key.Version, StringComparer.Ordinal)
			.Select(static group =>
			{
				WorkflowStepDescriptor newest = group.First().Step;
				return new DefinitionResponse
				{
					Kind = STEP_KIND,
					Name = group.Key.Name,
					Version = group.Key.Version,
					InputSchema = ParseSchema(newest.InputSchema),
					OutputSchema = ParseSchema(newest.OutputSchema),
					Label = newest.Label,
					Description = newest.Description,
					WorkerCount = group.Select(static entry => entry.WorkerId).Distinct(StringComparer.Ordinal).Count(),
				};
			});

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
