// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Options;

namespace GoldBull.Http;

/// <summary>
/// Gives the access token of an OAuth2 client without sending a request of its own on the caller's behalf, for callers
/// that put the token into something other than an HTTP client chain.
/// </summary>
public interface IOAuth2AccessTokenProvider
{
	/// <summary>Gets a usable access token, asking the token endpoint only when there is none.</summary>
	/// <param name="key">
	/// Which client asks: <c>handler:</c> followed by the name of a token handler, or <c>connection:</c> followed by the
	/// name of a connection. It is not the whole key of the store, see the remarks.
	/// </param>
	/// <param name="options">The settings of the client.</param>
	/// <param name="tokenClient">
	/// What sends the token request, for a caller with network settings of its own, or <see langword="null"/> for the HTTP
	/// client that <paramref name="options"/> names.
	/// </param>
	/// <param name="rejectedAccessToken">
	/// An access token that a server has just refused, or <see langword="null"/>. It is not handed out again.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the token.</returns>
	/// <remarks>
	/// The provider appends to <paramref name="key"/> a SHA-256 over the token endpoint, client id, grant type, scope and
	/// user name, and keeps the tokens in the <see cref="IOAuth2TokenStore"/> under the result. A change of any of the five
	/// gives a new key, and what was kept under the old one is not read again: a client whose refresh token is replaced at
	/// each use then has to be authorized anew.
	/// </remarks>
	ValueTask<OAuth2AccessToken> GetAccessTokenAsync(
		string key,
		OAuth2ClientOptions options,
		HttpMessageInvoker? tokenClient = null,
		string? rejectedAccessToken = null,
		CancellationToken cancellationToken = default);
}
