// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.TestIdentityProvider;

public sealed partial class LocalTestIdentityProvider
{
	private static string[] SplitScopes(string scope) => scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);

	private IResult Authorize(HttpContext context)
	{
		string clientId = context.Request.Query["client_id"].ToString();
		string redirectUri = context.Request.Query["redirect_uri"].ToString();
		string state = context.Request.Query["state"].ToString();
		string nonce = context.Request.Query["nonce"].ToString();
		string scope = context.Request.Query["scope"].ToString();

		// With nowhere to send the client back to, the error is the answer itself.
		if (redirectUri.Length == 0)
		{
			return Results.BadRequest(new { error = "invalid_request" });
		}

		UriBuilder redirect = new(redirectUri);

		// This fixture has no login page and no session concept - every request is auto-approved. A silent
		// ("prompt=none") check exists specifically to ask "is there already a session, without showing UI",
		// and a stateless auto-approver has no session to find, so the spec-correct answer is login_required,
		// exactly what a real identity provider would return here. Auto-approving prompt=none anyway let a browser
		// client's automatic silent-renew iframe race the real interactive redirect and corrupt its state.
		if (string.Equals(context.Request.Query["prompt"].ToString(), "none", StringComparison.Ordinal))
		{
			redirect.Query = $"error=login_required&state={Uri.EscapeDataString(state)}";
			return Results.Redirect(redirect.Uri.ToString());
		}

		if (ShowsLoginPage)
		{
			return Results.Content(LOGIN_PAGE, "text/html; charset=utf-8");
		}

		string codeChallenge = context.Request.Query["code_challenge"].ToString();
		string codeChallengeMethod = context.Request.Query["code_challenge_method"].ToString();

		// Discovery says S256 only, and a challenge without a method is the plain method of RFC 7636.
		if ((codeChallenge.Length > 0 && !string.Equals(codeChallengeMethod, "S256", StringComparison.Ordinal))
			|| (codeChallenge.Length == 0 && RequireProofKey))
		{
			redirect.Query = $"error=invalid_request&error_description={Uri.EscapeDataString("A code_challenge with the method S256 is required.")}&state={Uri.EscapeDataString(state)}";
			return Results.Redirect(redirect.Uri.ToString());
		}

		TestUser user = new(Subject, DisplayName, [.. Roles], SessionId);
		_users[user.Subject] = user;

		string code = Guid.NewGuid().ToString("N");
		_issuedCodes[code] = new AuthorizationCode(clientId, nonce, scope, user, codeChallenge, redirectUri);

		redirect.Query = $"code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(state)}";
		return Results.Redirect(redirect.Uri.ToString());
	}

	private IResult ExchangeCode(IFormCollection form, SecurityKey signingKey, string issuer, string accessTokenAudience)
	{
		if (!_issuedCodes.TryRemove(form["code"].ToString(), out AuthorizationCode? issuedCode))
		{
			return Results.BadRequest(new { error = "invalid_grant" });
		}

		// The address of the request that asked for the code. A client that leaves it out is not held to it.
		string redirectUri = form["redirect_uri"].ToString();

		if (redirectUri.Length > 0 && !string.Equals(redirectUri, issuedCode.RedirectUri, StringComparison.Ordinal))
		{
			return Results.BadRequest(new { error = "invalid_grant" });
		}

		// S256: the challenge is the hash of the verifier. The code is spent whether or not it matches.
		if (issuedCode.CodeChallenge.Length > 0)
		{
			byte[] expected = Encoding.ASCII.GetBytes(issuedCode.CodeChallenge);
			byte[] presented = Encoding.ASCII.GetBytes(Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString()))));

			if (!CryptographicOperations.FixedTimeEquals(expected, presented))
			{
				return Results.BadRequest(new { error = "invalid_grant" });
			}
		}

		DateTime now = DateTime.UtcNow;
		// The requested scope, echoed straight into the access_token's own "scope" claim - the claim shape a resource
		// server expects from a real issuer's token, so a caller-requested scope actually authorizes the call.
		string[] scopes = SplitScopes(issuedCode.Scope);
		string accessToken = MintAccessToken(signingKey, issuer, accessTokenAudience, issuedCode.User.Subject, scopes);

		// Required by a browser-hosted client's runtime whenever a token response carries both an access_token and an
		// id_token - even for the pure authorization-code flow, where OIDC core marks at_hash OPTIONAL. Without it that
		// runtime rejects the whole callback silently. ASP.NET Core's own handler does not require the claim for the
		// code flow, so adding it is safe for it.
		string atHash = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(accessToken))[..16]);
		List<Claim> idTokenClaims =
		[
			new Claim(JwtRegisteredClaimNames.Sub, issuedCode.User.Subject),
			new Claim("at_hash", atHash),
		];

		if (issuedCode.User.DisplayName is { } displayName)
		{
			idTokenClaims.Add(new Claim("name", displayName));
		}

		idTokenClaims.AddRange(issuedCode.User.Roles.Select(static role => new Claim("role", role)));

		if (issuedCode.User.SessionId is { } sessionId)
		{
			idTokenClaims.Add(new Claim("sid", sessionId));
		}

		if (!string.IsNullOrEmpty(issuedCode.Nonce))
		{
			// Only echoed when the client actually sent one - a request without a nonce (replay protection there
			// comes from PKCE and state) must not gain a nonce claim: an id_token that carries one anyway fails the
			// "if present, must equal what was sent" check, since the client has nothing to compare it against.
			idTokenClaims.Add(new Claim(JwtRegisteredClaimNames.Nonce, issuedCode.Nonce));
		}

		string idToken = MintToken(signingKey, issuer, issuedCode.ClientId, now, _idTokenLifetime, idTokenClaims);

		Dictionary<string, object> response = new(StringComparer.Ordinal)
		{
			["access_token"] = accessToken,
			["id_token"] = idToken,
			["token_type"] = "Bearer",
			["expires_in"] = (int)AccessTokenLifetime.TotalSeconds,
		};

		if (scopes.Contains(OFFLINE_ACCESS_SCOPE, StringComparer.Ordinal))
		{
			string refreshToken = Guid.NewGuid().ToString("N");

			lock (_grantsLock)
			{
				_activeRefreshTokens[refreshToken] = new RefreshGrant(issuedCode.User.Subject, scopes, Guid.NewGuid());
			}

			response["refresh_token"] = refreshToken;
		}

		return Results.Json(response);
	}

	private IResult Refresh(IFormCollection form, SecurityKey signingKey, string issuer, string accessTokenAudience)
	{
		string presented = form["refresh_token"].ToString();
		string requestedScope = form["scope"].ToString();
		string replacement = Guid.NewGuid().ToString("N");
		RefreshGrant? grant;
		string[] scopes;

		lock (_grantsLock)
		{
			if (_rotatedRefreshTokens.TryGetValue(presented, out Guid stolenChain))
			{
				_revokedChains.Add(stolenChain);
				return Results.BadRequest(new { error = "invalid_grant" });
			}

			if (!_activeRefreshTokens.TryGetValue(presented, out grant) || _revokedChains.Contains(grant.Chain))
			{
				return Results.BadRequest(new { error = "invalid_grant" });
			}

			scopes = requestedScope.Length == 0 ? grant.Scopes : SplitScopes(requestedScope);

			if (scopes.Except(grant.Scopes, StringComparer.Ordinal).Any())
			{
				return Results.BadRequest(new { error = "invalid_scope" });
			}

			_activeRefreshTokens.Remove(presented);
			_rotatedRefreshTokens[presented] = grant.Chain;
			_activeRefreshTokens[replacement] = grant;
		}

		Interlocked.Increment(ref _refreshCount);

		string resource = form["resource"].ToString();
		string accessToken = MintAccessToken(signingKey, issuer, resource.Length == 0 ? accessTokenAudience : resource, grant.Subject, scopes);

		return Results.Json(new Dictionary<string, object>(StringComparer.Ordinal)
		{
			["access_token"] = accessToken,
			["token_type"] = "Bearer",
			["expires_in"] = (int)AccessTokenLifetime.TotalSeconds,
			["refresh_token"] = replacement,
			["scope"] = string.Join(' ', scopes),
		});
	}

	private void Revoke(string token)
	{
		Interlocked.Increment(ref _revocationCount);

		lock (_grantsLock)
		{
			if (_activeRefreshTokens.Remove(token, out RefreshGrant? grant))
			{
				_revokedChains.Add(grant.Chain);
			}
			else if (_rotatedRefreshTokens.TryGetValue(token, out Guid chain))
			{
				_revokedChains.Add(chain);
			}
		}
	}

	private IResult EndSession(HttpContext context)
	{
		_endSessionHints.Enqueue(context.Request.Query["id_token_hint"].ToString());

		string returnAddress = context.Request.Query["post_logout_redirect_uri"].ToString();

		if (returnAddress.Length == 0)
		{
			return Results.Text("Signed out.");
		}

		UriBuilder redirect = new(returnAddress);
		string state = context.Request.Query["state"].ToString();

		if (state.Length > 0)
		{
			redirect.Query = $"state={Uri.EscapeDataString(state)}";
		}

		return Results.Redirect(redirect.Uri.ToString());
	}

	private IResult UserInfo(HttpContext context)
	{
		string authorization = context.Request.Headers.Authorization.ToString();
		string subject = Subject;

		if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
		{
			try
			{
				subject = new JwtSecurityTokenHandler().ReadJwtToken(authorization["Bearer ".Length..]).Subject;
			}
			catch (ArgumentException)
			{
				// What the handler throws for a text that is not a JWT, or whose parts do not decode.
				return Results.Json(new { error = "invalid_token" }, statusCode: StatusCodes.Status401Unauthorized);
			}
		}

		Dictionary<string, object> claims = new(StringComparer.Ordinal) { ["sub"] = subject };

		if (_users.TryGetValue(subject, out TestUser? user))
		{
			if (user.DisplayName is { } displayName)
			{
				claims["name"] = displayName;
			}

			if (user.Roles.Length > 0)
			{
				claims["role"] = user.Roles;
			}
		}

		return Results.Json(claims);
	}

	private string MintAccessToken(SecurityKey signingKey, string issuer, string audience, string subject, string[] scopes)
		=> MintToken(signingKey, issuer, audience, DateTime.UtcNow, AccessTokenLifetime,
		[
			new Claim(JwtRegisteredClaimNames.Sub, subject),
			new Claim("scope", string.Join(' ', scopes)),
			// So that two tokens of the same second differ.
			new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
			.. AccessTokenClaims.Select(static claim => new Claim(claim.Key, claim.Value)),
		]);
}
