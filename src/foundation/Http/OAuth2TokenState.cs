// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// The tokens of one OAuth2 client, as an <see cref="IOAuth2TokenStore"/> keeps them.
/// </summary>
/// <remarks><see cref="ToString"/> prints neither a token nor the hash. A serializer still reads every property.</remarks>
public sealed record OAuth2TokenState
{
	/// <summary>Gets the access token.</summary>
	public required string AccessToken { get; init; }

	/// <summary>Gets the token type, the scheme of the <c>Authorization</c> header such as <c>Bearer</c>.</summary>
	public required string TokenType { get; init; }

	/// <summary>Gets when the access token stops being used.</summary>
	public required DateTimeOffset ExpiresAt { get; init; }

	/// <summary>Gets the refresh token to use next, or <see langword="null"/> when the client has none.</summary>
	/// <remarks>It is the one the server issued last, and the configured one until the server issues another.</remarks>
	public string? RefreshToken { get; init; }

	/// <summary>
	/// Gets the SHA-256 of the configured refresh token that these tokens come from, as hexadecimal digits, or
	/// <see langword="null"/> when none is configured.
	/// </summary>
	/// <remarks>When the configured token no longer has this hash, it wins over <see cref="RefreshToken"/>.</remarks>
	public string? ConfiguredRefreshTokenHash { get; init; }

	// What ToString prints between the braces.
	private bool PrintMembers(StringBuilder builder)
	{
		builder.Append(CultureInfo.InvariantCulture, $"{nameof(TokenType)} = {TokenType}, {nameof(ExpiresAt)} = {ExpiresAt:O}");
		return true;
	}
}
