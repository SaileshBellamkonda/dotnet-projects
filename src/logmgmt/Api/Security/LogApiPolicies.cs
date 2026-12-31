// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Api.Security;

/// <summary>Registers the policies of the log API: each needs a scope, held in a <c>scope</c> or <c>scp</c> claim.</summary>
internal static class LogApiPolicies
{
	private static readonly string[] s_policies = [LogMgmtApiPolicyNames.READ, LogMgmtApiPolicyNames.READ_SENSITIVE, LogMgmtApiPolicyNames.HOLDS, LogMgmtApiPolicyNames.EXPORT];

	private static readonly string[] s_scopeClaimTypes = ["scope", "scp"];

	/// <summary>Adds the policies.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="options">The settings of the API.</param>
	/// <exception cref="InvalidOperationException">Thrown when <see cref="LogMgmtApiOptions.PolicyScopes"/> names an unknown policy or holds no single scope.</exception>
	public static void Add(IServiceCollection services, LogMgmtApiOptions options)
	{
		// A misspelt name would leave the policy it meant at its default without a word.
		foreach ((string policy, string scope) in options.PolicyScopes)
		{
			if (!s_policies.Contains(policy, StringComparer.Ordinal))
			{
				throw new InvalidOperationException($"{nameof(LogMgmtApiOptions.PolicyScopes)} names '{policy}', which is no policy of the log API.");
			}

			if (string.IsNullOrWhiteSpace(scope) || scope.Contains(' ', StringComparison.Ordinal))
			{
				throw new InvalidOperationException($"{nameof(LogMgmtApiOptions.PolicyScopes)} of '{policy}' must be one scope.");
			}
		}

		Microsoft.AspNetCore.Authorization.AuthorizationBuilder authorization = services.AddAuthorizationBuilder();
		foreach (string policy in s_policies)
		{
			if (options.DisableAuthorization)
			{
				_ = authorization.AddPolicy(policy, static builder => builder.RequireAssertion(static _ => true));
				continue;
			}

			string scope = options.PolicyScopes.GetValueOrDefault(policy, policy);
			_ = authorization.AddPolicy(policy, builder => builder
				.RequireAuthenticatedUser()
				.RequireAssertion(context => HasScope(context.User, scope)));
		}
	}

	// A scope claim holds a list separated by spaces.
	private static bool HasScope(ClaimsPrincipal caller, string scope)
		=> s_scopeClaimTypes.SelectMany(caller.FindAll)
			.Any(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Contains(scope, StringComparer.Ordinal));
}
