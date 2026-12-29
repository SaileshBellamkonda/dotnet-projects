// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Finds the headers a definition cannot set, and literal values that carry credentials. A guard against mistakes, not a proof.</summary>
internal static class RestSecretRules
{
	private static readonly string[] _reservedHeaders =
	[
		"Authorization", "Proxy-Authorization", "Cookie", "Host", "Forwarded",
		"X-HTTP-Method-Override", "X-HTTP-Method", "X-Method-Override", "X-Original-URL", "X-Rewrite-URL",
		// Framing and hop-by-hop headers belong to the HTTP client.
		"Content-Length", "Transfer-Encoding", "Connection", "Keep-Alive", "TE", "Trailer", "Upgrade", "Expect", "Proxy-Connection",
	];

	private static readonly string[] _credentialNames =
	[
		"authorization", "token", "secret", "password", "credential", "api-key", "apikey", "api_key", "access-key", "private-key",
		"subscription-key", "session", "signature",
	];

	internal static bool IsReservedHeader(string header)
		=> header.StartsWith("X-Forwarded-", StringComparison.OrdinalIgnoreCase) || _reservedHeaders.Contains(header, StringComparer.OrdinalIgnoreCase);

	internal static bool IsCredentialName(string name) => _credentialNames.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase));

	internal static bool HoldsSecret(string literal) => _secretValue.IsMatch(literal) || _secretValue.IsMatch(Uri.UnescapeDataString(literal));

	// An authorization scheme with its value, a JSON Web Token, a private key block, or a well known key prefix.
	// The non-backtracking engine keeps the search linear in text a publisher chooses; the source generator does not support it.
	private static readonly Regex _secretValue = new(
		"""
		(?:^|[^A-Za-z0-9])(?:(?i:bearer|basic|token)\s+[A-Za-z0-9._~+/=-]{8,}
		|eyJ[A-Za-z0-9_-]{5,}\.[A-Za-z0-9_-]{5,}\.
		|(?:sk|rk)[-_][A-Za-z0-9_-]{20,}
		|gh[pousr]_[A-Za-z0-9]{20,}
		|github_pat_[A-Za-z0-9_]{20,}
		|glpat-[A-Za-z0-9_-]{20,}
		|xox[abprs]-[A-Za-z0-9-]{10,}
		|(?:AKIA|ASIA)[0-9A-Z]{16}
		|AIza[A-Za-z0-9_-]{35})
		|-----BEGIN[A-Z ]*PRIVATE\ KEY
		""",
		RegexOptions.NonBacktracking | RegexOptions.IgnorePatternWhitespace);
}
