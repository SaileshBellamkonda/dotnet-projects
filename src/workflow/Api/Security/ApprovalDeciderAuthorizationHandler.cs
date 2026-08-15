// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Succeeds an <see cref="ApprovalDeciderRequirement"/> when the caller resolves to a signed-in user.
/// </summary>
/// <remarks>
/// The resolver is read from the request's services, so a host may register one of any lifetime. Without a request to
/// read it from, nothing succeeds.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection, so it is not actually unused.")]
internal sealed class ApprovalDeciderAuthorizationHandler : AuthorizationHandler<ApprovalDeciderRequirement>
{
	/// <inheritdoc/>
	protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ApprovalDeciderRequirement requirement)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(requirement);

		if (context.Resource is HttpContext http
			&& !string.IsNullOrWhiteSpace(http.RequestServices.GetService<IWorkflowApprovalUserResolver>()?.GetUserId(context.User)))
		{
			context.Succeed(requirement);
		}

		return Task.CompletedTask;
	}
}
