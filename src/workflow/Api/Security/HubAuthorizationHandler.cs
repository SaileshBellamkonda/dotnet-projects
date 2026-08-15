// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Succeeds a <see cref="HubRequirement"/> when the caller's token authorizes the route's task hub.
/// </summary>
/// <remarks>
/// Reads the route's <c>taskHub</c> segment off <see cref="AuthorizationHandlerContext.Resource"/>, cast to
/// <see cref="HttpContext"/> — the resource <c>AuthorizationMiddleware</c> passes for every routed request. A
/// caller with no hub claim is unrestricted regardless of whether the resource resolves (see
/// <see cref="HubRequirement.IsSatisfiedBy"/>); a caller with a hub claim but no resolvable route fails closed
/// instead of silently succeeding.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection, so it is not actually unused.")]
internal sealed class HubAuthorizationHandler : AuthorizationHandler<HubRequirement>
{
	/// <inheritdoc/>
	protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, HubRequirement requirement)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(requirement);

		string? taskHub = context.Resource is HttpContext http ? http.GetRouteValue("taskHub") as string : null;

		if (taskHub is not null)
		{
			if (HubRequirement.IsSatisfiedBy(context.User, taskHub))
			{
				context.Succeed(requirement);
			}

			return Task.CompletedTask;
		}

		// The route's hub could not be resolved from the resource. An unrestricted caller is still fine - there
		// was nothing to check against anyway - but a hub claim present with nothing to check it against fails
		// closed rather than succeeding by default.
		if (!context.User.HasClaim(claim => claim.Type == HubRequirement.CLAIM_TYPE))
		{
			context.Succeed(requirement);
		}

		return Task.CompletedTask;
	}
}
