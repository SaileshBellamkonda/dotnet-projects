// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

using GoldBull.Connections.Pipeline;
using GoldBull.Http;
using GoldBull.Http.Enums;
using GoldBull.Http.Options;

namespace GoldBull.Connections.Authentication;

/// <summary>Gets the OAuth2 access token of a connection through the <see cref="IOAuth2AccessTokenProvider"/>, under the key <c>connection:{name}</c>.</summary>
/// <param name="tokens">Keeps the tokens and requests new ones.</param>
/// <param name="secrets">Resolves the credentials of the client.</param>
/// <remarks>
/// <para>
/// The client is described by <c>Auth:TokenUrl</c>, <c>Auth:ClientId</c>, <c>Auth:ClientSecret</c> and <c>Auth:Scope</c>. With <c>Auth:RefreshToken</c>
/// the refresh token grant is used and the client secret is optional, else the client credentials grant.
/// </para>
/// </remarks>
internal sealed class ConnectionAccessTokenProvider(IOAuth2AccessTokenProvider tokens, IConnectionSecrets secrets) : IConnectionAccessTokenProvider
{
	private const string TOKEN_URL = "Auth:TokenUrl";

	private readonly ConcurrentDictionary<string, string[]> _handedOut = new(StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc />
	public async ValueTask<ConnectionAccessToken> GetAsync(ConnectionDefinition connection, string? rejectedToken, CancellationToken cancellationToken)
	{
		OAuth2AccessToken token = await AcquireAsync(connection, rejectedToken, cancellationToken).ConfigureAwait(false);
		return new ConnectionAccessToken(token.Value, token.ExpiresAt);
	}

	/// <summary>Gets the token with its type.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="rejectedToken">A token that a service refused, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A token that cancels the wait.</param>
	/// <returns>The access token.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the connection does not use OAuth2 or a setting is not usable.</exception>
	/// <exception cref="ConnectionException">Thrown when a secret cannot be used or no token could be got.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The invoker holds nothing to release, and a token request may still use it after this call was cancelled.")]
	public async ValueTask<OAuth2AccessToken> AcquireAsync(ConnectionDefinition connection, string? rejectedToken, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		if (!string.Equals(connection.GetOptional("Auth:Kind"), OAuth2Authenticator.KIND, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' does not authenticate with {OAuth2Authenticator.KIND}.");
		}

		OAuth2ClientOptions options = await ReadClientAsync(connection, cancellationToken).ConfigureAwait(false);
		OutboundAddressGuardOptions network = await ConnectionNetwork.ReadAsync(secrets, connection, cancellationToken).ConfigureAwait(false);
		HttpMessageInvoker client = new(new TokenTransport(network, HiddenTelemetry.IsReference(connection, TOKEN_URL)));

		OAuth2AccessToken token;
		try
		{
			token = await tokens.GetAccessTokenAsync($"connection:{connection.Name}", options, client, rejectedToken, cancellationToken).ConfigureAwait(false);
		}
		catch (OutboundAddressBlockedException)
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.AddressBlocked);
		}
		catch (HttpRequestException exception)
		{
			// The inner exceptions name hosts and addresses, so only the status goes on
			throw new ConnectionException(connection.Name, Reason(exception)) { StatusCode = (int?)exception.StatusCode };
		}
		catch (Exception exception) when (exception is TimeoutException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.Timeout);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// The answer of the endpoint was not a token
			throw new ConnectionException(connection.Name, ConnectionFailureReason.Rejected);
		}

		// Both go into a header next
		_ = Credential.Whole(connection, token.TokenType);
		_ = Credential.Whole(connection, token.Value);
		_ = _handedOut.AddOrUpdate(
			connection.Name,
			static (_, value) => [value],
			static (_, kept, value) => kept[^1] == value ? kept : [kept[^1], value],
			token.Value);
		return token;
	}

	/// <summary>Gets the last two access tokens that were handed out for a connection, for a redaction.</summary>
	/// <param name="connectionName">The connection.</param>
	/// <returns>The tokens, none when none was asked for.</returns>
	public IReadOnlyList<string> HandedOut(string connectionName) => _handedOut.TryGetValue(connectionName, out string[]? kept) ? kept : [];

	private static ConnectionFailureReason Reason(HttpRequestException exception) => exception.StatusCode switch
	{
		null when exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded => ConnectionFailureReason.ResponseTooLarge,
		null => ConnectionFailureReason.Unreachable,
		HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ConnectionFailureReason.Unauthorized,
		_ => ConnectionFailureReason.Rejected,
	};

	// The resolved secrets live in these options, in memory, for the one call
	private async ValueTask<OAuth2ClientOptions> ReadClientAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		string? address = await Credential.ReadAsync(secrets, connection, TOKEN_URL, cancellationToken).ConfigureAwait(false);
		if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? endpoint) || (endpoint.Scheme != Uri.UriSchemeHttps && endpoint.Scheme != Uri.UriSchemeHttp))
		{
			throw new InvalidOperationException($"The setting '{TOKEN_URL}' of the connection '{connection.Name}' is not an absolute http or https address.");
		}

		string clientId = await Credential.RequireAsync(secrets, connection, "Auth:ClientId", cancellationToken).ConfigureAwait(false);
		string? refreshToken = await Credential.ReadAsync(secrets, connection, "Auth:RefreshToken", cancellationToken).ConfigureAwait(false);
		bool refreshes = !string.IsNullOrEmpty(refreshToken);
		string? clientSecret = refreshes
			? await Credential.ReadAsync(secrets, connection, "Auth:ClientSecret", cancellationToken).ConfigureAwait(false)
			: await Credential.RequireAsync(secrets, connection, "Auth:ClientSecret", cancellationToken).ConfigureAwait(false);

		return new OAuth2ClientOptions
		{
			TokenEndpoint = endpoint,
			ClientId = clientId,
			ClientSecret = clientSecret,
			GrantType = refreshes ? OAuth2GrantType.RefreshToken : OAuth2GrantType.ClientCredentials,
			RefreshToken = refreshes ? refreshToken : null,
			Scope = connection.GetOptional("Auth:Scope"),
		};
	}
}
