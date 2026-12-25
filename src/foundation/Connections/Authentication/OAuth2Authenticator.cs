// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

using GoldBull.Http;

namespace GoldBull.Connections.Authentication;

/// <summary>Sends the OAuth2 access token of the connection and replaces it when the service answers 401.</summary>
/// <param name="tokens">Where the tokens come from.</param>
internal sealed class OAuth2Authenticator(ConnectionAccessTokenProvider tokens) : IConnectionAuthenticator
{
	/// <summary>The kind, the value of <c>Auth:Kind</c>.</summary>
	public const string KIND = "OAuth2";

	/// <inheritdoc />
	public string Kind => KIND;

	/// <inheritdoc />
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		OAuth2AccessToken token = await tokens.AcquireAsync(connection, rejectedToken: null, cancellationToken).ConfigureAwait(false);
		Credential.SetAuthorization(request, token.TokenType, token.Value);
	}

	/// <inheritdoc />
	public async ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(response);

		// Only the token that was sent is replaced: another request may already have got a new one
		if (response.StatusCode != HttpStatusCode.Unauthorized
			|| response.RequestMessage is not { } sent
			|| !sent.Headers.NonValidated.TryGetValues("Authorization", out HeaderStringValues values))
		{
			return false;
		}

		string header = values.ToString();
		int space = header.IndexOf(' ', StringComparison.Ordinal);
		if (space < 0)
		{
			return false;
		}

		_ = await tokens.AcquireAsync(connection, header[(space + 1)..], cancellationToken).ConfigureAwait(false);
		return true;
	}
}
