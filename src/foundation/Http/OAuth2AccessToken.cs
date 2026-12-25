// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// An access token that an <see cref="IOAuth2AccessTokenProvider"/> hands out.
/// </summary>
/// <remarks><see cref="ToString"/> does not print the token. A serializer still reads every property.</remarks>
public sealed record OAuth2AccessToken
{
	/// <summary>Gets the access token.</summary>
	public required string Value { get; init; }

	/// <summary>Gets the token type, the scheme of the <c>Authorization</c> header such as <c>Bearer</c>.</summary>
	public required string TokenType { get; init; }

	/// <summary>Gets when the token stops being used.</summary>
	public required DateTimeOffset ExpiresAt { get; init; }

	// What ToString prints between the braces.
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append(CultureInfo.InvariantCulture, $"{nameof(TokenType)} = {TokenType}, {nameof(ExpiresAt)} = {ExpiresAt:O}");
		return true;
	}
}
