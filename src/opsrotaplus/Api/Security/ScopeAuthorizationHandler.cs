// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authorization;

namespace GoldBull.OpsRotaPlus.Api.Security;

[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class ScopeAuthorizationHandler : AuthorizationHandler<ScopeRequirement>
{
	protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ScopeRequirement requirement)
	{
		if (requirement.IsSatisfiedBy(context.User))
		{
			context.Succeed(requirement);
		}

		// No Fail() here: another handler may satisfy the same requirement.
		return Task.CompletedTask;
	}
}
