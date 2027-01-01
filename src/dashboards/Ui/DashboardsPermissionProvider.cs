// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;

using GoldBull.Ui;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui;

// Only hides what would be refused; the catalog decides. A browser has no authorizer to ask, so it shows the commands to
// every signed-in user.
[SuppressMessage("Performance", "CA1812", Justification = "Created by the service provider.")]
internal sealed class DashboardsPermissionProvider(AuthenticationStateProvider authenticationStateProvider, IServiceProvider services)
	: CachedUiPermissionProvider(authenticationStateProvider)
{
	public override string ModuleId => DashboardsUiModule.ID;

	protected override async Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
	{
		HashSet<string> granted = new(StringComparer.Ordinal);

		if (user.Identity?.IsAuthenticated != true)
		{
			return granted;
		}

		if (services.GetService<IDashboardAuthorizer>() is { } authorizer && services.GetService<IDashboardPrincipalProvider>() is { } principals)
		{
			if (await principals.GetPrincipalAsync(cancellationToken).ConfigureAwait(false) is not { } principal
				|| !await authorizer.IsAllowedAsync(principal, DashboardAction.Create, access: null, cancellationToken).ConfigureAwait(false))
			{
				return granted;
			}
		}

		granted.Add(DashboardsUiPermissions.CREATE);

		return granted;
	}
}
