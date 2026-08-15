// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Succeeds a <see cref="ScopeRequirement"/> when the caller's token carries the required scope.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection, so it is not actually unused.")]
internal sealed class ScopeAuthorizationHandler : AuthorizationHandler<ScopeRequirement>
{
	/// <inheritdoc/>
	protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ScopeRequirement requirement)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(requirement);

		if (requirement.IsSatisfiedBy(context.User))
		{
			context.Succeed(requirement);
		}

		// Deliberately no Fail() on the negative branch. Failing here would veto the whole policy even if another
		// handler could satisfy the same requirement, which is the extension point this leaves open.
		return Task.CompletedTask;
	}
}
