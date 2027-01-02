// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace GoldBull.OpsRotaPlus.Ui.Services;

/// <summary>Says which of the OpsRotaPlus policies of the host the signed in user passes.</summary>
internal sealed class OpsRotaPlusPermissionProvider(AuthenticationStateProvider authentication, IAuthorizationService authorization)
	: CachedUiPermissionProvider(authentication)
{
	/// <inheritdoc/>
	public override string ModuleId => OpsRotaPlusUiModule.ID;

	/// <inheritdoc/>
	protected override async Task<IReadOnlySet<string>> LoadPermissionsAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
	{
		HashSet<string> granted = new(StringComparer.Ordinal);

		foreach (string policy in OpsRotaPlusApiPolicyNames.All)
		{
			if ((await authorization.AuthorizeAsync(user, policy).ConfigureAwait(false)).Succeeded)
			{
				granted.Add(policy);
			}
		}

		return granted;
	}
}
