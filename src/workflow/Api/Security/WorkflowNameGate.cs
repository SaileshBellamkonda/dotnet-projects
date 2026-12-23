// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Security;

/// <summary>The endpoint metadata that declares a route's <see cref="WorkflowNameTreatment"/>.</summary>
/// <param name="Treatment">How the route handles names.</param>
internal sealed record WorkflowNameTreatmentMetadata(WorkflowNameTreatment Treatment);

/// <summary>The endpoint metadata that shows a route sits behind the name gate.</summary>
internal sealed class WorkflowNameGateMarker
{
	/// <summary>Gets the one instance.</summary>
	public static WorkflowNameGateMarker Instance { get; } = new();
}

/// <summary>
/// Refuses a caller restricted to some workflow names on every route that has not declared how it handles names.
/// </summary>
/// <remarks>
/// <strong>Fail-closed.</strong> The gate is a filter on a route group, so a route added to the group is covered without
/// anyone remembering to ask. A route that declares a <see cref="WorkflowNameTreatment"/> passes the gate. An unrestricted
/// caller always passes, so a host that never restricts anyone sees no change. The patterns are read once per request, and
/// the filter runs after the route's authorization policy.
/// </remarks>
internal static class WorkflowNameGate
{
	/// <summary>Puts every route of a group behind the name gate.</summary>
	/// <param name="group">The group to cover.</param>
	/// <returns><paramref name="group"/>, for chaining.</returns>
	public static RouteGroupBuilder WithNameGate(this RouteGroupBuilder group)
	{
		group.WithMetadata(WorkflowNameGateMarker.Instance);
		group.AddEndpointFilter(static async (context, next) =>
		{
			HttpContext http = context.HttpContext;

			if (http.GetEndpoint()?.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>() is not null)
			{
				return await next(context).ConfigureAwait(false);
			}

			string taskHub = http.Request.RouteValues["taskHub"] as string ?? string.Empty;
			IReadOnlyList<string> patterns = await WorkflowNameAccess.GetPatternsAsync(http, taskHub, http.RequestAborted).ConfigureAwait(false);

			return WorkflowNamePatterns.IsUnrestricted(patterns)
				? await next(context).ConfigureAwait(false)
				: TypedResults.Problem("The caller is restricted to some workflow names, which this route does not apply.", statusCode: StatusCodes.Status403Forbidden);
		});

		return group;
	}

	/// <summary>Declares how a route handles workflow names.</summary>
	/// <typeparam name="TBuilder">The type of the convention builder.</typeparam>
	/// <param name="builder">The route to declare.</param>
	/// <param name="treatment">How the route handles names.</param>
	/// <returns><paramref name="builder"/>, for chaining.</returns>
	public static TBuilder WithNameTreatment<TBuilder>(this TBuilder builder, WorkflowNameTreatment treatment)
		where TBuilder : IEndpointConventionBuilder
		=> builder.WithMetadata(new WorkflowNameTreatmentMetadata(treatment));
}
