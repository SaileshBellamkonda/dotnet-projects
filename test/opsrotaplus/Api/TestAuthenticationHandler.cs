// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Signs a request in from two headers, so a test says who calls and with which scopes. A request without either header
/// is anonymous.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the authentication services.")]
internal sealed class TestAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
	: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
	public const string SCHEME = "Test";

	public const string USER_HEADER = "X-Test-User";

	public const string SCOPES_HEADER = "X-Test-Scopes";

	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		bool hasUser = Request.Headers.TryGetValue(USER_HEADER, out Microsoft.Extensions.Primitives.StringValues user);
		bool hasScopes = Request.Headers.TryGetValue(SCOPES_HEADER, out Microsoft.Extensions.Primitives.StringValues scopes);

		if (!hasUser && !hasScopes)
		{
			return Task.FromResult(AuthenticateResult.NoResult());
		}

		List<Claim> claims = [];

		if (hasUser)
		{
			claims.Add(new Claim("sub", user.ToString()));
		}

		if (hasScopes)
		{
			claims.Add(new Claim("scope", scopes.ToString()));
		}

		ClaimsPrincipal principal = new(new ClaimsIdentity(claims, SCHEME));
		return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SCHEME)));
	}
}
