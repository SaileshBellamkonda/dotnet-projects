// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;

using GoldBull.Http.Enums;
using GoldBull.Http.Models;
using GoldBull.Http.Options;

namespace GoldBull.Http.Internal;

/// <summary>
/// Gets access tokens from the token endpoint and keeps them in the <see cref="IOAuth2TokenStore"/>, with the last state of each key in memory.
/// </summary>
/// <param name="store">The store that keeps the tokens.</param>
/// <param name="httpClientFactory">Creates the client that sends a token request when the caller gives none.</param>
/// <param name="timeProvider">Decides when a token expires.</param>
internal sealed class OAuth2AccessTokenProvider(IOAuth2TokenStore store, IHttpClientFactory httpClientFactory, TimeProvider timeProvider) : IOAuth2AccessTokenProvider
{
	// A token is given up this long before the server stops accepting it, so that it does not expire on the way
	private static readonly TimeSpan _expirySkew = TimeSpan.FromSeconds(30);

	// A token whose lifetime the server does not name is used no longer than this
	private static readonly TimeSpan _unnamedLifetime = TimeSpan.FromHours(1);

	// A token request does not end with the caller that started it, so it has a limit of its own, the default one of HttpClient
	private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(100);

	private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

	/// <inheritdoc />
	public async ValueTask<OAuth2AccessToken> GetAccessTokenAsync(
		string key,
		OAuth2ClientOptions options,
		HttpMessageInvoker? tokenClient = null,
		string? rejectedAccessToken = null,
		CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(options);

		string storeKey = $"{key}#{ClientHash(options)}";
		string? configuredHash = string.IsNullOrWhiteSpace(options.RefreshToken) ? null : Hash(options.RefreshToken);
		Entry entry = _entries.GetOrAdd(storeKey, static _ => new Entry());

		// Read before the state: a caller shares what is obtained from here on
		int seen = entry.Version;
		OAuth2TokenState? cached = entry.State;
		if (IsUsable(cached, configuredHash, rejectedAccessToken))
		{
			HttpTelemetry.TokenNeeded("reused");
			return ToAccessToken(cached);
		}

		try
		{
			await entry.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
			HttpTelemetry.TokenNeeded("cancelled");
			throw;
		}

		// From here the gate belongs to the renewal, which goes on when this caller no longer waits for it
		Task<(OAuth2TokenState State, string Outcome)> renewal = RenewAsync(entry, seen, storeKey, options, tokenClient, configuredHash, rejectedAccessToken);
		try
		{
			(OAuth2TokenState state, string outcome) = await renewal.WaitAsync(cancellationToken).ConfigureAwait(false);
			HttpTelemetry.TokenNeeded(outcome);
			return ToAccessToken(state);
		}
		catch
		{
			// Nobody may be left to see how a renewal ends that the caller gave up on
			_ = renewal.ContinueWith(
				static task => _ = task.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			HttpTelemetry.TokenNeeded(cancellationToken.IsCancellationRequested ? "cancelled" : "failed");
			throw;
		}
	}

	// Takes no token of a caller: the server may replace the refresh token as soon as it has the request, so the answer has to be kept
	private async Task<(OAuth2TokenState State, string Outcome)> RenewAsync(
		Entry entry,
		int seen,
		string storeKey,
		OAuth2ClientOptions options,
		HttpMessageInvoker? tokenClient,
		string? configuredHash,
		string? rejectedAccessToken)
	{
		try
		{
			// A token obtained while the caller waited is for it too, even one that lives no longer than the margin
			OAuth2TokenState? cached = entry.State;
			if (entry.Version == seen ? IsUsable(cached, configuredHash, rejectedAccessToken) : IsFor(cached, configuredHash, rejectedAccessToken))
			{
				return (cached, "reused");
			}

			using CancellationTokenSource limit = new(_requestTimeout, timeProvider);
			bool acquired = false;
			try
			{
				OAuth2TokenState state = await store.UpdateAsync(
					storeKey,
					async (kept, updateToken) =>
					{
						if (IsUsable(kept, configuredHash, rejectedAccessToken))
						{
							return kept;
						}

						acquired = true;

						// A changed configured refresh token wins over the one that was kept
						string? refreshToken = kept is not null && string.Equals(kept.ConfiguredRefreshTokenHash, configuredHash, StringComparison.Ordinal)
							? kept.RefreshToken
							: options.RefreshToken;
						return await AcquireAsync(options, tokenClient, refreshToken, configuredHash, updateToken).ConfigureAwait(false);
					},
					limit.Token).ConfigureAwait(false);

				entry.Keep(state);
				return (state, !acquired ? "reused" : rejectedAccessToken is null ? "acquired" : "refreshed_after_401");
			}
			catch (OperationCanceledException) when (limit.IsCancellationRequested)
			{
				throw new TimeoutException("The OAuth2 token request did not finish within its time limit.");
			}
		}
		finally
		{
			_ = entry.Gate.Release();
		}
	}

	private bool IsUsable([NotNullWhen(true)] OAuth2TokenState? state, string? configuredHash, string? rejectedAccessToken) =>
		IsFor(state, configuredHash, rejectedAccessToken) && timeProvider.GetUtcNow() < state.ExpiresAt;

	// Whether the token belongs to these settings and has not been refused, however long it still lives
	private static bool IsFor([NotNullWhen(true)] OAuth2TokenState? state, string? configuredHash, string? rejectedAccessToken) =>
		state is not null
		&& string.Equals(state.ConfiguredRefreshTokenHash, configuredHash, StringComparison.Ordinal)
		&& !string.Equals(state.AccessToken, rejectedAccessToken, StringComparison.Ordinal);

	private static OAuth2AccessToken ToAccessToken(OAuth2TokenState state) =>
		new() { Value = state.AccessToken, TokenType = state.TokenType, ExpiresAt = state.ExpiresAt };

	// The settings that decide whose token it is. Each part is preceded by its length, so that no two sets of parts read alike.
	private static string ClientHash(OAuth2ClientOptions options)
	{
		StringBuilder parts = new();
		foreach (string? part in (string?[])[options.TokenEndpoint?.AbsoluteUri, options.ClientId, options.GrantType.ToString(), options.Scope, options.Username, options.Code, options.RedirectUri?.OriginalString])
		{
			_ = parts.Append(CultureInfo.InvariantCulture, $"{part?.Length ?? 0}:{part}");
		}

		return Hash(parts.ToString());
	}

	private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

	private async Task<OAuth2TokenState> AcquireAsync(
		OAuth2ClientOptions options, HttpMessageInvoker? tokenClient, string? refreshToken, string? configuredHash, CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();

		try
		{
			using HttpRequestMessage request = BuildRequest(options, refreshToken);

			// Stamped before the request leaves, so the token can never be considered younger than it is
			DateTimeOffset requestedAt = timeProvider.GetUtcNow();

			// Without a name the token request goes through the dedicated client the registration adds, never the unnamed one
			HttpMessageInvoker client = tokenClient ?? httpClientFactory.CreateClient(
				string.IsNullOrWhiteSpace(options.HttpClientName) ? OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME : options.HttpClientName);
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			_ = response.EnsureSuccessStatusCode();

			string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			OAuth2TokenResponse? tokenResponse = JsonSerializer.Deserialize(json, HttpJsonGenerationContext.Instance.OAuth2TokenResponse);
			if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.AccessToken))
			{
				throw new InvalidOperationException("Failed to acquire OAuth2 access token.");
			}

			tokenResponse.StampIssuedAt(requestedAt);

			return new OAuth2TokenState
			{
				AccessToken = tokenResponse.AccessToken,
				TokenType = string.IsNullOrWhiteSpace(tokenResponse.TokenType) ? "Bearer" : tokenResponse.TokenType,
				ExpiresAt = tokenResponse.ExpiresAt is { } expiresAt ? expiresAt - _expirySkew : requestedAt + _unnamedLifetime,
				RefreshToken = string.IsNullOrWhiteSpace(tokenResponse.RefreshToken) ? refreshToken : tokenResponse.RefreshToken,
				ConfiguredRefreshTokenHash = configuredHash,
			};
		}
		finally
		{
			HttpTelemetry.TokenEndpointCalled(Stopwatch.GetElapsedTime(started));
		}
	}

	private static HttpRequestMessage BuildRequest(OAuth2ClientOptions options, string? refreshToken)
	{
		Dictionary<string, string> content = BuildContent(options, refreshToken);
		HttpRequestMessage request = new(HttpMethod.Post, options.TokenEndpoint);

		// Set credentials in Authorization header if using BasicAuthHeader transport
		if (options.CredentialTransport == CredentialTransportMethod.BasicAuthHeader)
		{
			// RFC 6749 section 2.3.1: both parts are form-encoded before they are joined and Base64-encoded
			string credentials = $"{System.Net.WebUtility.UrlEncode(options.ClientId)}:{System.Net.WebUtility.UrlEncode(options.ClientSecretDecoded ?? string.Empty)}";
			request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
		}

		request.Content = new FormUrlEncodedContent(content);
		return request;
	}

	private static Dictionary<string, string> BuildContent(OAuth2ClientOptions options, string? refreshToken)
	{
		Dictionary<string, string> dict = new()
		{
			{ "client_id", options.ClientId ?? string.Empty }
		};

		// Add client_secret if using RequestBody transport method
		if (options.CredentialTransport == CredentialTransportMethod.RequestBody)
		{
			dict["client_secret"] = options.ClientSecretDecoded ?? string.Empty;
		}

		// Add scope if provided in OAuth2ClientOptions
		if (!string.IsNullOrWhiteSpace(options.Scope))
		{
			dict["scope"] = options.Scope;
		}

		// Build parameters based on the configured OAuth2GrantType
		switch (options.GrantType)
		{
			case OAuth2GrantType.ClientCredentials:
				dict["grant_type"] = "client_credentials";
				break;

			case OAuth2GrantType.AuthorizationCode:
				dict["grant_type"] = "authorization_code";
				dict["code"] = options.Code ?? string.Empty;
				if (options.RedirectUri is not null)
				{
					dict["redirect_uri"] = options.RedirectUri.ToString();
				}

				break;

			case OAuth2GrantType.Password:
				dict["grant_type"] = "password";
				dict["username"] = options.Username ?? string.Empty;
				dict["password"] = options.PasswordDecoded ?? string.Empty;
				break;

			case OAuth2GrantType.RefreshToken:
				dict["grant_type"] = "refresh_token";
				dict["refresh_token"] = refreshToken ?? string.Empty;
				break;

			default:
				throw new NotSupportedException($"Unsupported grant type: {options.GrantType}");
		}

		return dict;
	}

	// The gate has no wait handle unless one is asked for, so there is nothing to dispose.
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A SemaphoreSlim without a wait handle holds nothing to release.")]
	private sealed class Entry
	{
		private volatile OAuth2TokenState? _state;
		private volatile int _version;

		public SemaphoreSlim Gate { get; } = new(1, 1);

		public OAuth2TokenState? State => _state;

		// How many times a state was kept
		public int Version => _version;

		// Only the holder of the gate calls this
		public void Keep(OAuth2TokenState state)
		{
			_state = state;
			_version++;
		}
	}
}
