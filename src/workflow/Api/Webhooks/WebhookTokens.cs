// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>What the token schemes share: reading the authorization header and comparing tokens in fixed time.</summary>
internal static class WebhookTokens
{
	/// <summary>What an accepted token is, for the log.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	internal const string REQUIREMENT = "a token of at least 32 characters";

	/// <summary>The fewest characters a token may have.</summary>
	private const int MIN_TOKEN_LENGTH = 32;

	/// <summary>Checks whether a token is long enough to be used.</summary>
	/// <param name="token">The token.</param>
	/// <returns><see langword="true"/> from 32 characters on.</returns>
	public static bool IsLongEnough(string token) => token.Length >= MIN_TOKEN_LENGTH;

	/// <summary>Reads the parameter of an <c>Authorization</c> header of one kind, sent exactly once.</summary>
	/// <param name="headers">The headers.</param>
	/// <param name="scheme">The authorization scheme, compared without case.</param>
	/// <param name="parameter">The text after the scheme.</param>
	/// <returns><see langword="true"/> when the header is of this kind.</returns>
	public static bool TryGetAuthorization(IHeaderDictionary headers, string scheme, [NotNullWhen(true)] out string? parameter)
	{
		parameter = WebhookSignatures.TryGetSingle(headers, "Authorization", out string? value)
			&& AuthenticationHeaderValue.TryParse(value, out AuthenticationHeaderValue? parsed)
			&& string.Equals(parsed.Scheme, scheme, StringComparison.OrdinalIgnoreCase)
			? parsed.Parameter
			: null;
		return !string.IsNullOrEmpty(parameter);
	}

	/// <summary>Checks a presented token against the secrets of the hook.</summary>
	/// <param name="secrets">The tokens the hook accepts; one shorter than 32 characters accepts nothing.</param>
	/// <param name="token">The presented token.</param>
	/// <returns><see langword="true"/> when one matches. Both sides are hashed and compared in fixed time, so the length shows nothing.</returns>
	public static bool Matches(IReadOnlyList<string> secrets, string token)
	{
		byte[] presented = Hash(token);
		bool matched = false;
		foreach (string secret in secrets)
		{
			matched |= CryptographicOperations.FixedTimeEquals(presented, Hash(secret)) & IsLongEnough(secret);
		}

		return matched;
	}

	/// <summary>Hashes a text for a fixed time comparison.</summary>
	/// <param name="value">The text.</param>
	/// <returns>The SHA-256 of its UTF-8 bytes.</returns>
	public static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
