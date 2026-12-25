// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Options;

namespace GoldBull.Http.Handlers;

/// <summary>
/// Puts an OAuth2 access token on each request and sends a request again once when the token is refused.
/// </summary>
/// <remarks>
/// <para>
/// The handler holds no token: it asks the <see cref="IOAuth2AccessTokenProvider"/>, because <see cref="IHttpClientFactory"/> replaces handler
/// chains, and with them this handler, while the application runs.
/// </para>
/// </remarks>
/// <seealso cref="OAuth2ClientOptions"/>
internal sealed class OAuth2TokenHandler : DelegatingHandler
{
	private readonly OAuth2ClientOptions _options;
	private readonly IOAuth2AccessTokenProvider _tokens;
	private readonly string _key;

	/// <summary>
	/// Initializes a new instance of the <see cref="OAuth2TokenHandler"/> class.
	/// </summary>
	/// <param name="options">The <see cref="OAuth2ClientOptions"/> configuration.</param>
	/// <param name="tokens">Where the tokens come from.</param>
	/// <param name="key">The name the tokens are kept under, without any secret.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public OAuth2TokenHandler(OAuth2ClientOptions options, IOAuth2AccessTokenProvider tokens, string key)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(tokens);
		ArgumentNullException.ThrowIfNull(key);

		_options = options;
		_tokens = tokens;
		_key = key;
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
	/// Puts an access token on the request. A 401 Unauthorized response makes the handler
	/// replace the token it just sent (and only that token) and send a copy of the request once with the new token; the request
	/// content is buffered first so the copy carries the same body.
	/// </para>
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The retry copy becomes the RequestMessage of the returned response and holds only buffered bytes, so there is nothing to release; the caller disposes the response.")]
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		// Ensure a valid token is available
		OAuth2AccessToken token = await _tokens.GetAccessTokenAsync(_key, _options, cancellationToken: cancellationToken).ConfigureAwait(false);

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
		OAuth2AccessToken refreshed = await _tokens.GetAccessTokenAsync(_key, _options, rejectedAccessToken: token.Value, cancellationToken: cancellationToken).ConfigureAwait(false);

		// The copy is not disposed here: the returned response refers to it as its RequestMessage
		HttpRequestMessage retry = await CloneAsync(request, cancellationToken).ConfigureAwait(false);
		retry.Headers.Authorization = CreateAuthorization(refreshed);

		return await base.SendAsync(retry, cancellationToken).ConfigureAwait(false);
	}

	private static AuthenticationHeaderValue CreateAuthorization(OAuth2AccessToken token) => new(token.TokenType, token.Value);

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
}
