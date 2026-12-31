// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Server;

// The user is who the server signed in: in an interactive circuit the circuit's user, in a request that request's. The
// owner key is the subject claim with the issuer the claim itself names, so no issuer has to be configured.
internal sealed class ClaimsDashboardPrincipalProvider(IServiceProvider services, DashboardOptions options) : IDashboardPrincipalProvider
{
	private const string SUBJECT_CLAIM = "sub";

	// Claims added from the user info endpoint carry the sign-in scheme as their issuer.
	private const string SCHEME_ISSUER = "OpenIdConnect";

	public async ValueTask<DashboardPrincipal?> GetPrincipalAsync(CancellationToken cancellationToken = default)
	{
		ClaimsPrincipal? user = await UserAsync().WaitAsync(cancellationToken).ConfigureAwait(false);

		if (user?.Identity is not { IsAuthenticated: true }
			|| user.FindFirst(SUBJECT_CLAIM) is not { } subject
			|| string.IsNullOrWhiteSpace(subject.Value)
			|| string.IsNullOrWhiteSpace(subject.Issuer)
			|| subject.Issuer == SCHEME_ISSUER)
		{
			return null;
		}

		string[] roles = [.. user.Identities.SelectMany(static identity => identity.FindAll(identity.RoleClaimType)).Select(static claim => claim.Value).Distinct(StringComparer.Ordinal)];
		bool administrator = !string.IsNullOrWhiteSpace(options.AdministratorRole) && roles.Contains(options.AdministratorRole, StringComparer.Ordinal);

		return new DashboardPrincipal(subject.Issuer, subject.Value, roles, administrator);
	}

	private async Task<ClaimsPrincipal?> UserAsync()
	{
		if (services.GetService<AuthenticationStateProvider>() is { } authentication)
		{
			try
			{
				return (await authentication.GetAuthenticationStateAsync().ConfigureAwait(false)).User;
			}
			catch (InvalidOperationException)
			{
				// The server's provider holds a user only for components; an endpoint has the request's.
			}
		}

		return services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
	}
}
