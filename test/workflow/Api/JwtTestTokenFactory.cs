// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Mints real, signed JWTs against a locally generated key, so a test can prove a genuinely successful
/// authenticated call - not just that an unauthenticated one is rejected.
/// </summary>
/// <remarks>
/// <para>
/// The API's <c>Authority</c> normally triggers real OIDC discovery over HTTPS, which nothing in this repo's test
/// environment can serve. <see cref="WorkflowApiFactory.WithLocalJwtSigningKey"/> pairs with this type to bypass discovery
/// entirely and validate against a key the test controls, so a 200 OK from a secured host is provable rather than assumed.
/// </para>
/// <para>
/// Public because <c>Workflow.Store.Http.Tests</c> reuses it through a <c>ProjectReference</c>, matching this repo's
/// fixture-reuse-over-duplication convention.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Reused from Workflow.Store.Http.Tests via ProjectReference.")]
public static class JwtTestTokenFactory
{
	/// <summary>Generates a fresh symmetric signing key, unique per call.</summary>
	/// <returns>A key suitable for both signing a token here and validating it via <c>WithLocalJwtSigningKey</c>.</returns>
	public static SecurityKey CreateSigningKey() => new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));

	/// <summary>Mints a signed JWT carrying the given scopes and, optionally, a hub restriction.</summary>
	/// <param name="signingKey">The key to sign with - must be the same key the validating host is configured with.</param>
	/// <param name="issuer">The <c>iss</c> claim, which must match the validating host's expected issuer.</param>
	/// <param name="audience">The <c>aud</c> claim, which must match the validating host's expected audience.</param>
	/// <param name="scopes">The scope names to grant, written as one space-delimited claim of type <paramref name="scopeClaimType"/>.</param>
	/// <param name="hubs">
	/// The task hubs to grant, written as one space-delimited <c>workflow_hub</c> claim, or <see langword="null"/>
	/// (the default) to omit the claim entirely, which leaves the token unrestricted.
	/// </param>
	/// <param name="scopeClaimType">
	/// The claim type the scopes are written under: <c>scope</c> (the default), or <c>scp</c> as Microsoft Entra ID
	/// emits delegated scopes.
	/// </param>
	/// <param name="subject">The <c>sub</c> claim, or <see langword="null"/> to omit it, as an application's own token from some issuers does.</param>
	/// <param name="claims">Further claims to carry, written as they are given.</param>
	/// <returns>The encoded JWT, ready to attach as a bearer token.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="signingKey"/>, <paramref name="issuer"/>, <paramref name="audience"/>, or <paramref name="scopes"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="scopeClaimType"/> is <see langword="null"/>, empty, or white space.</exception>
	public static string CreateToken(
		SecurityKey signingKey,
		string issuer,
		string audience,
		IEnumerable<string> scopes,
		IEnumerable<string>? hubs = null,
		string scopeClaimType = "scope",
		string? subject = "test-subject",
		IEnumerable<Claim>? claims = null)
	{
		ArgumentNullException.ThrowIfNull(signingKey);
		ArgumentNullException.ThrowIfNull(issuer);
		ArgumentNullException.ThrowIfNull(audience);
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentException.ThrowIfNullOrWhiteSpace(scopeClaimType);

		SigningCredentials credentials = new(signingKey, SecurityAlgorithms.HmacSha256);
		List<Claim> carried = [new Claim(scopeClaimType, string.Join(' ', scopes)), .. claims ?? []];

		if (subject is not null)
		{
			carried.Add(new Claim(JwtRegisteredClaimNames.Sub, subject));
		}

		if (hubs is not null)
		{
			carried.Add(new Claim("workflow_hub", string.Join(' ', hubs)));
		}

		JwtSecurityToken token = new(
			issuer,
			audience,
			carried,
			expires: DateTime.UtcNow.AddMinutes(5),
			signingCredentials: credentials);

		return new JwtSecurityTokenHandler().WriteToken(token);
	}
}
