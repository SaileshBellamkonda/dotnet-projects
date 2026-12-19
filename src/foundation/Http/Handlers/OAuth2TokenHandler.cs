// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Http.Enums;
using GoldBull.Http.Models;
using GoldBull.Http.Options;

namespace GoldBull.Http.Handlers;

/// <summary>
/// Handles OAuth2 token acquisition, caching, and injection into HTTP requests.
/// </summary>
/// <remarks>
/// <para>
/// Thread-safe handler using <see cref="SemaphoreSlim"/> for concurrency control during token operations.
/// Automatically refreshes expired tokens and retries on 401 Unauthorized responses.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = new OAuth2ClientOptions
/// {
///     ClientId = &quot;client-id&quot;,
///     ClientSecret = &quot;client-secret&quot;,
///     TokenEndpoint = new Uri(&quot;https://auth.example.com/token&quot;),
///     GrantType = OAuth2GrantType.ClientCredentials
/// };
/// var handler = new OAuth2TokenHandler(options, httpClientFactory);
/// </code>
/// </example>
/// <seealso cref="OAuth2ClientOptions"/>
/// <seealso cref="OAuth2TokenResponse"/>
internal sealed class OAuth2TokenHandler : DelegatingHandler, IDisposable
{
	private readonly OAuth2ClientOptions _oAuth2ClientOptions;
	private readonly HttpClient _httpClient;
	private volatile OAuth2TokenResponse? _tokenResponse;
	private readonly SemaphoreSlim _tokenSemaphore = new(1, 1);
	private string? _refreshToken;
	private bool _disposed;

	/// <summary>
	/// Initializes a new instance of the <see cref="OAuth2TokenHandler"/> class.
	/// </summary>
	/// <param name="oAuth2ClientOptions">The <see cref="OAuth2ClientOptions"/> configuration.</param>
	/// <param name="httpClientFactory">The <see cref="IHttpClientFactory"/> for creating HTTP clients.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="oAuth2ClientOptions"/> or <paramref name="httpClientFactory"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Validates parameters and initializes the HTTP client used for token requests: the client named by <see cref="OAuth2ClientOptions.HttpClientName"/>,
	/// or the one named <see cref="OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME"/> when no name is set.
	/// </remarks>
	/// <example>
	/// <code>
	/// var options = serviceProvider.GetRequiredService&lt;IOptions&lt;OAuth2ClientOptions&gt;&gt;().Value;
	/// var factory = serviceProvider.GetRequiredService&lt;IHttpClientFactory&gt;();
	/// var handler = new OAuth2TokenHandler(options, factory);
	/// </code>
	/// </example>
	public OAuth2TokenHandler(OAuth2ClientOptions oAuth2ClientOptions, IHttpClientFactory httpClientFactory)
	{
		ArgumentNullException.ThrowIfNull(oAuth2ClientOptions);
		ArgumentNullException.ThrowIfNull(httpClientFactory);

		_oAuth2ClientOptions = oAuth2ClientOptions;
		_refreshToken = oAuth2ClientOptions.RefreshToken;
		// Without a name the token request goes through the dedicated client the registration adds, never the unnamed one
		_httpClient = string.IsNullOrWhiteSpace(oAuth2ClientOptions.HttpClientName)
						? httpClientFactory.CreateClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME)
						: httpClientFactory.CreateClient(oAuth2ClientOptions.HttpClientName);
	}

	/// <summary>
	/// Sends an HTTP request with OAuth2 token injection and automatic retry on 401 responses.
	/// </summary>
	/// <param name="request">The outgoing HTTP request.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the <see cref="HttpResponseMessage"/> from the server.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when token acquisition fails or the acquired token is invalid.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Acquires and injects OAuth2 access tokens and caches them for reuse. A 401 Unauthorized response makes the handler
	/// replace the token it just sent (and only that token) and send a copy of the request once with the new token; the request
	/// content is buffered first so the copy carries the same body.
	/// </para>
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The retry copy becomes the RequestMessage of the returned response and holds only buffered bytes, so there is nothing to release; the caller disposes the response.")]
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		// Ensure a valid token is available
		OAuth2TokenResponse token = await GetTokenAsync(null, cancellationToken).ConfigureAwait(false);

		// A retry needs the body again, so buffer it before the first send consumes it
		if (request.Content is not null)
		{
			await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
		}

		// Inject the access token into the Authorization header using AuthenticationHeaderValue
		request.Headers.Authorization = CreateAuthorization(token);

		// Proceed with the request through the pipeline
		HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

		if (response.StatusCode != System.Net.HttpStatusCode.Unauthorized)
		{
			return response;
		}

		// The token was rejected: replace exactly that token (a concurrent request may already have), then retry once with a
		// copy of the request, because a request message cannot be sent twice and still carries the rejected token
		response.Dispose();
		OAuth2TokenResponse refreshed = await GetTokenAsync(token.AccessToken, cancellationToken).ConfigureAwait(false);

		// The copy is not disposed here: the returned response refers to it as its RequestMessage
		HttpRequestMessage retry = await CloneAsync(request, cancellationToken).ConfigureAwait(false);
		retry.Headers.Authorization = CreateAuthorization(refreshed);

		return await base.SendAsync(retry, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Gets a usable token, acquiring a new one under the lock when the cached one is missing, expired or was rejected.
	/// </summary>
	/// <param name="rejectedAccessToken">The access token the server just rejected, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the token to use.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// The cached token is read once under the lock and replaced only if it is still unusable there, so of several requests that
	/// all had the same token rejected only the first acquires a new one and the others reuse it. A token a concurrent request
	/// has already replaced is never thrown away.
	/// </para>
	/// </remarks>
	private async Task<OAuth2TokenResponse> GetTokenAsync(string? rejectedAccessToken, CancellationToken cancellationToken)
	{
		OAuth2TokenResponse? current = _tokenResponse;
		if (IsUsable(current, rejectedAccessToken))
		{
			HttpTelemetry.TokenNeeded("reused");
			return current;
		}

		// Use SemaphoreSlim to avoid concurrent token requests
		try
		{
			await _tokenSemaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			HttpTelemetry.TokenNeeded("cancelled");
			throw;
		}

		try
		{
			// Double-check after acquiring the semaphore: another request may have acquired a token meanwhile
			current = _tokenResponse;
			if (IsUsable(current, rejectedAccessToken))
			{
				HttpTelemetry.TokenNeeded("reused");
				return current;
			}

			OAuth2TokenResponse acquired = await MeasureAcquireAsync(cancellationToken).ConfigureAwait(false);
			HttpTelemetry.TokenNeeded(rejectedAccessToken is null ? "acquired" : "refreshed_after_401");
			_tokenResponse = acquired;
			return acquired;
		}
		finally
		{
			_tokenSemaphore.Release();
		}
	}

	private async Task<OAuth2TokenResponse> MeasureAcquireAsync(CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();

		try
		{
			return await AcquireTokenAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			HttpTelemetry.TokenNeeded(cancellationToken.IsCancellationRequested ? "cancelled" : "failed");
			throw;
		}
		finally
		{
			HttpTelemetry.TokenEndpointCalled(Stopwatch.GetElapsedTime(started));
		}
	}

	private static bool IsUsable([NotNullWhen(true)] OAuth2TokenResponse? token, string? rejectedAccessToken) =>
		token is not null
		&& !token.IsExpired(DateTimeOffset.UtcNow)
		&& !string.Equals(token.AccessToken, rejectedAccessToken, StringComparison.Ordinal);

	private static AuthenticationHeaderValue CreateAuthorization(OAuth2TokenResponse token) =>
		new(string.IsNullOrWhiteSpace(token.TokenType) ? "Bearer" : token.TokenType, token.AccessToken);

	/// <summary>
	/// Copies a request whose content is already buffered, so it can be sent a second time.
	/// </summary>
	/// <param name="request">The request that was sent.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the copy.</returns>
	private static async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		HttpRequestMessage clone = new(request.Method, request.RequestUri)
		{
			Version = request.Version,
			VersionPolicy = request.VersionPolicy,
		};

		foreach (KeyValuePair<string, IEnumerable<string>> header in request.Headers)
		{
			_ = clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
		}

		foreach (KeyValuePair<string, object?> option in request.Options)
		{
			clone.Options.Set(new HttpRequestOptionsKey<object?>(option.Key), option.Value);
		}

		if (request.Content is not null)
		{
			ByteArrayContent content = new(await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false));
			foreach (KeyValuePair<string, IEnumerable<string>> header in request.Content.Headers)
			{
				_ = content.Headers.TryAddWithoutValidation(header.Key, header.Value);
			}

			clone.Content = content;
		}

		return clone;
	}

	/// <summary>
	/// Acquires an OAuth2 access token from the configured token endpoint.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns an <see cref="OAuth2TokenResponse"/> containing the access token and metadata.
	/// </returns>
	/// <exception cref="InvalidOperationException">Thrown when the token acquisition fails or returns an invalid response.</exception>
	/// <exception cref="HttpRequestException">Thrown when the HTTP request to the token endpoint fails.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// <para>
	/// Constructs the token request based on the configured grant type, sends it to the OAuth2 server,
	/// and deserializes the response. Caches refresh tokens when provided by the server.
	/// </para>
	/// </remarks>
	private async Task<OAuth2TokenResponse> AcquireTokenAsync(CancellationToken cancellationToken)
	{
		// Build the token request content based on OAuth2GrantType
		Dictionary<string, string> content = BuildTokenRequestContent();

		using HttpRequestMessage request = new(HttpMethod.Post, _oAuth2ClientOptions.TokenEndpoint);

		// Set credentials in Authorization header if using BasicAuthHeader transport
		if (_oAuth2ClientOptions.CredentialTransport == CredentialTransportMethod.BasicAuthHeader)
		{
			// RFC 6749 section 2.3.1: both parts are form-encoded before they are joined and Base64-encoded
			string credentials = $"{System.Net.WebUtility.UrlEncode(_oAuth2ClientOptions.ClientId)}:{System.Net.WebUtility.UrlEncode(_oAuth2ClientOptions.ClientSecretDecoded ?? string.Empty)}";
			string encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials));
			request.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
		}

		request.Content = new FormUrlEncodedContent(content);

		// Stamped before the request leaves, so the token can never be considered younger than it is
		DateTimeOffset requestedAt = DateTimeOffset.UtcNow;

		// Send the token request using the configured HttpClient
		using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();

		// Parse the token response using JsonSerializer and HttpJsonGenerationContext
		string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		OAuth2TokenResponse? tokenResponse = JsonSerializer.Deserialize(json, HttpJsonGenerationContext.Instance.OAuth2TokenResponse);

		if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
		{
			throw new InvalidOperationException("Failed to acquire OAuth2 access token.");
		}

		tokenResponse.StampIssuedAt(requestedAt);

		// Keep a rotated refresh token with this handler; the options object is shared and must not change
		if (!string.IsNullOrWhiteSpace(tokenResponse.RefreshToken))
		{
			_refreshToken = tokenResponse.RefreshToken;
		}

		return tokenResponse;
	}

	/// <summary>
	/// Builds the form-encoded content for an OAuth2 token request based on the configured grant type.
	/// </summary>
	/// <returns>
	/// A <see cref="Dictionary{TKey, TValue}"/> containing the request parameters as key-value pairs.
	/// </returns>
	/// <exception cref="NotSupportedException">Thrown when an unsupported grant type is configured.</exception>
	/// <remarks>
	/// <para>
	/// Includes client credentials based on the transport method and adds grant-type-specific parameters
	/// such as authorization code, username/password, or refresh token.
	/// </para>
	/// </remarks>
	/// <seealso cref="OAuth2GrantType"/>
	/// <seealso cref="CredentialTransportMethod"/>
	private Dictionary<string, string> BuildTokenRequestContent()
	{
		Dictionary<string, string> dict = new()
		{
			{ "client_id", _oAuth2ClientOptions.ClientId ?? string.Empty }
		};

		// Add client_secret if using RequestBody transport method
		if (_oAuth2ClientOptions.CredentialTransport == CredentialTransportMethod.RequestBody)
		{
			dict["client_secret"] = _oAuth2ClientOptions.ClientSecretDecoded ?? string.Empty;
		}

		// Add scope if provided in OAuth2ClientOptions
		if (!string.IsNullOrWhiteSpace(_oAuth2ClientOptions.Scope))
		{
			dict["scope"] = _oAuth2ClientOptions.Scope;
		}

		// Build parameters based on the configured OAuth2GrantType
		switch (_oAuth2ClientOptions.GrantType)
		{
			case OAuth2GrantType.ClientCredentials:
				dict["grant_type"] = "client_credentials";
				break;

			case OAuth2GrantType.AuthorizationCode:
				dict["grant_type"] = "authorization_code";
				dict["code"] = _oAuth2ClientOptions.Code ?? string.Empty;
				if (_oAuth2ClientOptions.RedirectUri is not null)
				{
					dict["redirect_uri"] = _oAuth2ClientOptions.RedirectUri.ToString();
				}

				break;

			case OAuth2GrantType.Password:
				dict["grant_type"] = "password";
				dict["username"] = _oAuth2ClientOptions.Username ?? string.Empty;
				dict["password"] = _oAuth2ClientOptions.PasswordDecoded ?? string.Empty;
				break;

			case OAuth2GrantType.RefreshToken:
				dict["grant_type"] = "refresh_token";
				dict["refresh_token"] = _refreshToken ?? string.Empty;
				break;

			default:
				throw new NotSupportedException($"Unsupported grant type: {_oAuth2ClientOptions.GrantType}");
		}

		return dict;
	}

	/// <summary>
	/// Releases managed and unmanaged resources used by the handler.
	/// </summary>
	/// <param name="disposing">
	/// <see langword="true"/> to release both managed and unmanaged resources;
	/// <see langword="false"/> to release only unmanaged resources.
	/// </param>
	/// <remarks>
	/// Disposes the <see cref="SemaphoreSlim"/> instance and calls the base class dispose method.
	/// </remarks>
	protected override void Dispose(bool disposing)
	{
		if (!_disposed)
		{
			if (disposing)
			{
				// Dispose managed resources: SemaphoreSlim
				_tokenSemaphore.Dispose();
			}
			_disposed = true;
		}
		// Call base class Dispose method
		base.Dispose(disposing);
	}

	public new void Dispose()
	{
		Dispose(true);
		GC.SuppressFinalize(this);
	}
}
