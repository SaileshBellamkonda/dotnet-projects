// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Contracts;
using GoldBull.Workflow.Api.Security;
using GoldBull.Workflow.Limits;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Maps the limit and fairness endpoints onto a task-hub-scoped route group: the limits of a hub with their usage, its
/// fairness settings, the weight and cap of single fairness keys, and the usage of those keys.
/// </summary>
/// <remarks>
/// A hub whose store does not implement <see cref="IWorkflowLimitStore"/> answers <c>501</c>; the hub is checked first, so
/// an unknown one is <c>404</c>. The data covers the whole hub and names tenants, so the routes state no name treatment
/// and a caller restricted to some workflow names is refused.
/// </remarks>
internal static class WorkflowLimitEndpoints
{
	/// <summary>Maps every limit and fairness endpoint under the task-hub group.</summary>
	/// <param name="group">The <c>{taskHub}</c>-scoped route group.</param>
	/// <returns>The group, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
	public static RouteGroupBuilder MapWorkflowLimitEndpoints(this RouteGroupBuilder group)
	{
		ArgumentNullException.ThrowIfNull(group);

		group.MapLimitList();
		group.MapLimitRead();
		group.MapLimitSet();
		group.MapLimitDelete();
		group.MapFairnessSettingsRead();
		group.MapFairnessSettingsSet();
		group.MapFairnessKeySet();
		group.MapFairnessKeyDelete();
		group.MapFairnessUsage();

		return group;
	}

	private static void MapLimitList(this RouteGroupBuilder group)
		=> group.MapGet("/limits", static async Task<Results<Ok<IReadOnlyList<WorkflowLimitDefinition>>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				return TypedResults.Ok(await limits.ListLimitsAsync(cancellationToken).ConfigureAwait(false));
			})
			.WithName("ListLimits")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Lists the limits the hub defines, ordered by name.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_READ);

	private static void MapLimitRead(this RouteGroupBuilder group)
		=> group.MapGet("/limits/{name}", static async Task<Results<Ok<WorkflowLimitStatusResponse>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string name,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				IReadOnlyList<WorkflowLimitUsage> usage = await limits.GetLimitUsageAsync(name, cancellationToken).ConfigureAwait(false);
				IReadOnlyList<WorkflowLimitDefinition> definitions = await limits.ListLimitsAsync(cancellationToken).ConfigureAwait(false);
				WorkflowLimitDefinition? definition = definitions.FirstOrDefault(limit => string.Equals(limit.Name, name, StringComparison.Ordinal));

				// A name with steps but no definition is shown: it is why those steps wait.
				return definition is null && usage.Count == 0
					? TypedResults.NotFound()
					: TypedResults.Ok(new WorkflowLimitStatusResponse { Definition = definition, Usage = usage });
			})
			.WithName("GetLimit")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Reads one limit and what runs and waits under it.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_READ);

	private static void MapLimitSet(this RouteGroupBuilder group)
		=> group.MapPut("/limits/{name}", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string name,
				WorkflowLimitDefinition definition,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				if (!string.Equals(definition.Name, name, StringComparison.Ordinal))
				{
					return Refused("The name of the limit must be the one in the route.");
				}

				try
				{
					definition.Validate();
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}

				await limits.SetLimitAsync(definition, cancellationToken: cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			})
			.WithName("SetLimit")
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Adds a limit or replaces the one of the same name.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_MANAGE);

	private static void MapLimitDelete(this RouteGroupBuilder group)
		=> group.MapDelete("/limits/{name}", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string name,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				return await limits.DeleteLimitAsync(name, cancellationToken).ConfigureAwait(false)
					? TypedResults.NoContent()
					: TypedResults.NotFound();
			})
			.WithName("DeleteLimit")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Removes a limit. Steps that name it wait until it is defined again.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_MANAGE);

	private static void MapFairnessSettingsRead(this RouteGroupBuilder group)
		=> group.MapGet("/fairness", static async Task<Results<Ok<WorkflowFairnessSettings>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				return TypedResults.Ok(await limits.GetFairnessSettingsAsync(cancellationToken).ConfigureAwait(false));
			})
			.WithName("GetFairnessSettings")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Reads the fairness settings of the hub.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_READ);

	private static void MapFairnessSettingsSet(this RouteGroupBuilder group)
		=> group.MapPut("/fairness", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				WorkflowFairnessSettings settings,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				try
				{
					settings.Validate();
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}

				await limits.SetFairnessSettingsAsync(settings, cancellationToken: cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			})
			.WithName("SetFairnessSettings")
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Replaces the fairness settings of the hub.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_MANAGE);

	private static void MapFairnessKeySet(this RouteGroupBuilder group)
		=> group.MapPut("/fairness/keys/{key}", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string key,
				WorkflowFairnessKey configuration,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				if (!string.Equals(configuration.Key, key, StringComparison.Ordinal))
				{
					return Refused("The fairness key must be the one in the route.");
				}

				try
				{
					configuration.Validate();
				}
				catch (ArgumentException exception)
				{
					return Refused(exception.Message);
				}

				await limits.SetFairnessKeyAsync(configuration, cancellationToken: cancellationToken).ConfigureAwait(false);
				return TypedResults.NoContent();
			})
			.WithName("SetFairnessKey")
			.ProducesProblemCodes([StatusCodes.Status400BadRequest, StatusCodes.Status501NotImplemented])
			.WithSummary("Sets the weight and running cap of one fairness key.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_MANAGE);

	private static void MapFairnessKeyDelete(this RouteGroupBuilder group)
		=> group.MapDelete("/fairness/keys/{key}", static async Task<Results<NoContent, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				string key,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				return await limits.DeleteFairnessKeyAsync(key, cancellationToken).ConfigureAwait(false)
					? TypedResults.NoContent()
					: TypedResults.NotFound();
			})
			.WithName("DeleteFairnessKey")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary("Removes the configuration of a fairness key, which takes the defaults of the hub again.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_MANAGE);

	private static void MapFairnessUsage(this RouteGroupBuilder group)
		=> group.MapGet("/fairness/usage", static async Task<Results<Ok<IReadOnlyList<WorkflowFairnessUsage>>, NotFound, ProblemHttpResult>> (
				HttpContext context,
				string taskHub,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveLimits(taskHub) is not { } limits)
				{
					return context.LacksLimitStore(taskHub) ? LimitFacetUnavailable() : TypedResults.NotFound();
				}

				return TypedResults.Ok(await limits.GetFairnessUsageAsync(cancellationToken).ConfigureAwait(false));
			})
			.WithName("GetFairnessUsage")
			.ProducesProblemCodes([StatusCodes.Status501NotImplemented])
			.WithSummary($"Reads what runs and waits under the {WorkflowLimitConstants.MAX_FAIRNESS_USAGE_KEYS} fairness keys with the most waiting steps.")
			.RequireAuthorization(WorkflowApiPolicies.LIMITS_READ);

	/// <summary>Resolves the hub's store, when the hub exists and its store enforces limits.</summary>
	private static IWorkflowLimitStore? ResolveLimits(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) as IWorkflowLimitStore;

	/// <summary>Tells a hub whose store enforces no limits from a hub that is not there.</summary>
	private static bool LacksLimitStore(this HttpContext context, string taskHub)
		=> context.RequestServices.GetKeyedService<IWorkflowStore>(taskHub) is not (null or IWorkflowLimitStore);

	private static ProblemHttpResult LimitFacetUnavailable()
		=> TypedResults.Problem(
			"The configured store for this task hub does not implement the limit facet.",
			statusCode: StatusCodes.Status501NotImplemented);

	private static ProblemHttpResult Refused(string reason)
		=> TypedResults.Problem(reason, statusCode: StatusCodes.Status400BadRequest);
}
