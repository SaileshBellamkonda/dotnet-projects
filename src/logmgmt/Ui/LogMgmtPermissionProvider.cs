// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.LogMgmt.Ui;

/// <summary>
/// The permissions of the log module. The log API has no route that says what a caller may do, so every signed-in user is
/// offered the screens, and the API refuses a user who may not.
/// </summary>
/// <param name="authentication">Who is signed in.</param>
internal sealed class LogMgmtPermissionProvider(AuthenticationStateProvider authentication) : CachedUiPermissionProvider(authentication)
{
	/// <inheritdoc/>
	public override string ModuleId => LogMgmtUiModule.ID;

	/// <inheritdoc/>
	protected override Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
		=> Task.FromResult<IReadOnlySet<string>>(user.Identity?.IsAuthenticated == true
			? new HashSet<string>(StringComparer.Ordinal) { LogMgmtUiPermissions.SEARCH, LogMgmtUiPermissions.RETENTION }
			: new HashSet<string>(StringComparer.Ordinal));
}
