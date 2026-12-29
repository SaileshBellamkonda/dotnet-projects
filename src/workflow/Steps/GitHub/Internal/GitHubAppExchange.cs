// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Http;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>What a connection says about the app it signs in as.</summary>
/// <param name="baseAddress">The address of the REST API.</param>
/// <param name="appId">The id or the client id of the app.</param>
/// <param name="installationId">The id of the installation.</param>
/// <param name="privateKey">The private key of the app as PEM.</param>
/// <remarks>Not a record: the generated text form would print the key.</remarks>
internal sealed class GitHubAppSettings(Uri baseAddress, string appId, string installationId, string privateKey)
{
	public Uri BaseAddress { get; } = baseAddress;

	public string AppId { get; } = appId;

	public string InstallationId { get; } = installationId;

	public string PrivateKey { get; } = privateKey;
}

/// <summary>Sends the requests that a GitHub App signs itself, over a client that obeys the address rules of the connection.</summary>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="clock">Gives the time of the signed token and of the time limit.</param>
/// <param name="logger">Where it is logged why a connection cannot sign in, if anywhere.</param>
/// <remarks>
/// Every failure is a <see cref="ConnectionException"/>, which holds nothing that was sent or answered. The log names the setting that is wrong and
/// never its value.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class GitHubAppExchange(IConnectionSecrets secrets, TimeProvider clock, ILogger? logger)
{
	private const string APP_ID = "Auth:AppId";

	private const string INSTALLATION_ID = "Auth:InstallationId";

	private const string PRIVATE_KEY = "Auth:PrivateKey";

	private const string REFERENCE = "secret:";

	// An installation token answer lists the repositories of a restricted installation
	private const int MAX_ANSWER_BYTES = 1024 * 1024;

	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

	/// <summary>Reads what a connection says about its app.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the reading.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the settings.</returns>
	/// <exception cref="ConnectionException">A setting is missing or cannot be used.</exception>
	public async ValueTask<GitHubAppSettings> ReadSettingsAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		string? address = await secrets.ReadAsync(connection, "BaseAddress", cancellationToken).ConfigureAwait(false);
		if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? baseAddress)
			|| (baseAddress.Scheme != Uri.UriSchemeHttps && baseAddress.Scheme != Uri.UriSchemeHttp))
		{
			throw Unusable(connection, "'BaseAddress' is not an absolute http or https address.");
		}

		string appId = await secrets.ReadAsync(connection, APP_ID, cancellationToken).ConfigureAwait(false) is { Length: > 0 } app
			? app
			: throw Unusable(connection, $"'{APP_ID}' is missing.");

		string? installationId = await secrets.ReadAsync(connection, INSTALLATION_ID, cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrEmpty(installationId) || !installationId.All(char.IsAsciiDigit))
		{
			throw Unusable(connection, $"'{INSTALLATION_ID}' is not a number.");
		}

		// A key written into the settings themselves is refused: the redaction of a connection finds references
		if (connection.GetOptional(PRIVATE_KEY)?.StartsWith(REFERENCE, StringComparison.Ordinal) != true
			|| await secrets.ReadAsync(connection, PRIVATE_KEY, cancellationToken).ConfigureAwait(false) is not { Length: > 0 } privateKey)
		{
			throw Unusable(connection, $"'{PRIVATE_KEY}' is not a '{REFERENCE}' reference to a key.");
		}

		return new GitHubAppSettings(baseAddress, appId, installationId, privateKey);
	}

	/// <summary>Signs in as the app and asks for a token of the installation.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="settings">What the connection says about its app.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the exchange.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the token and when it expires.</returns>
	/// <exception cref="ConnectionException">The key cannot sign, or GitHub cannot be reached or gives no token.</exception>
	public async Task<(string Token, DateTimeOffset ExpiresAt)> ExchangeAsync(
		ConnectionDefinition connection, GitHubAppSettings settings, CancellationToken cancellationToken)
	{
		GitHubInstallationToken answer = await SendAsync(
			connection, settings, HttpMethod.Post, $"app/installations/{settings.InstallationId}/access_tokens",
			GitHubJsonContext.Default.GitHubInstallationToken, cancellationToken).ConfigureAwait(false);

		// The token goes into a header next. Its length and form are GitHub's to choose, so only what a header cannot hold is refused.
		return answer is { Token: { Length: > 0 } token, ExpiresAt: { } expiresAt } && !token.AsSpan().ContainsAnyExceptInRange('!', '~')
			? (token, expiresAt)
			: throw Failed(connection, ConnectionFailureReason.Rejected);
	}

	/// <summary>Signs in as the app and asks which app that is.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="settings">What the connection says about its app.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the id of the app and its name in addresses.</returns>
	/// <exception cref="ConnectionException">The key cannot sign, or GitHub cannot be reached or does not name the app.</exception>
	public async Task<(long Id, string Slug)> ReadAppAsync(
		ConnectionDefinition connection, GitHubAppSettings settings, CancellationToken cancellationToken)
	{
		GitHubAppReply answer = await SendAsync(
			connection, settings, HttpMethod.Get, "app", GitHubJsonContext.Default.GitHubAppReply, cancellationToken).ConfigureAwait(false);

		return answer is { Id: > 0, Slug: { Length: > 0 } slug } ? (answer.Id, slug) : throw Failed(connection, ConnectionFailureReason.Rejected);
	}

	// Sends one request signed as the app
	private async Task<TReply> SendAsync<TReply>(
		ConnectionDefinition connection, GitHubAppSettings settings, HttpMethod method, string path, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
	{
		Uri address = ConnectionRequestUri.Create(connection.Name, settings.BaseAddress, path);
		using HttpRequestMessage request = new(method, address);
		GitHubRequestHeaders.Add(request, connection);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Sign(connection, settings));

		OutboundAddressGuardOptions network = await ReadNetworkAsync(connection, cancellationToken).ConfigureAwait(false);
		using HttpMessageHandler transport = OutboundAddressGuard.CreateHandler(network);
		using HttpMessageInvoker client = new(transport, disposeHandler: false);
		using CancellationTokenSource limit = new(s_timeout, clock);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, limit.Token);
		try
		{
			using HttpResponseMessage response = await client.SendAsync(request, linked.Token).ConfigureAwait(false);
			return await ReadAnswerAsync(connection, response, replyType, linked.Token).ConfigureAwait(false);
		}
		catch (OutboundAddressBlockedException)
		{
			throw Failed(connection, ConnectionFailureReason.AddressBlocked);
		}
		catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
		{
			throw Failed(connection, ConnectionFailureReason.ResponseTooLarge);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
		{
			// The exception is not kept: its message can quote the service
			throw Failed(connection, ConnectionFailureReason.Unreachable);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw Failed(connection, ConnectionFailureReason.Timeout);
		}
	}

	private async Task<TReply> ReadAnswerAsync<TReply>(
		ConnectionDefinition connection, HttpResponseMessage response, JsonTypeInfo<TReply> replyType, CancellationToken cancellationToken)
		where TReply : class
	{
		if (!response.IsSuccessStatusCode)
		{
			// GitHub answers 404 for an installation that is not one of the app
			ConnectionFailureReason reason = response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
				? ConnectionFailureReason.Unauthorized
				: ConnectionFailureReason.Rejected;
			throw Failed(connection, reason, (int)response.StatusCode);
		}

		await response.Content.LoadIntoBufferAsync(MAX_ANSWER_BYTES, cancellationToken).ConfigureAwait(false);
		byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
		TReply? answer;
		try
		{
			answer = JsonSerializer.Deserialize(body, replyType);
		}
		catch (JsonException)
		{
			// The message is not kept: it can quote the body
			answer = null;
		}

		return answer ?? throw Failed(connection, ConnectionFailureReason.Rejected, (int)response.StatusCode);
	}

	private string Sign(ConnectionDefinition connection, GitHubAppSettings settings)
	{
		try
		{
			return GitHubAppJwt.Create(settings.AppId, settings.PrivateKey, clock.GetUtcNow());
		}
		catch (Exception exception) when (exception is ArgumentException or CryptographicException)
		{
			// The exception is not kept: it can quote the key
			Log(connection, $"'{PRIVATE_KEY}' does not name an unencrypted RSA private key in PEM form.");
			throw new ConnectionException(connection.Name, ConnectionFailureReason.SecretUnavailable);
		}
	}

	// The same settings as those of the client of a connection
	private async ValueTask<OutboundAddressGuardOptions> ReadNetworkAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		OutboundAddressGuardOptions options = new()
		{
			AllowPrivate = connection.GetBoolean("Network:AllowPrivate"),
			AllowLoopback = connection.GetBoolean("Network:AllowLoopback"),
		};
		if (connection.GetOptional("Network:Proxy") is not { Length: > 0 } proxy)
		{
			return options;
		}

		// The proxy resolves the target name, so the guard is only as good as the rules of the proxy
		if (!connection.GetBoolean("Network:ProxyEnforcesAddressPolicy")
			|| !Uri.TryCreate(proxy, UriKind.Absolute, out Uri? address)
			|| (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.RequestRefused);
		}

		options.Proxy = address;
		options.ProxyEnforcesAddressPolicy = true;

		string? userName = await secrets.ReadAsync(connection, "Network:ProxyUserName", cancellationToken).ConfigureAwait(false);
		string? password = await secrets.ReadAsync(connection, "Network:ProxyPassword", cancellationToken).ConfigureAwait(false);
		if (userName is not null || password is not null)
		{
			options.ProxyCredentials = new NetworkCredential(userName, password);
		}

		return options;
	}

	private ConnectionException Unusable(ConnectionDefinition connection, string problem)
	{
		Log(connection, problem);
		return new ConnectionException(connection.Name, ConnectionFailureReason.RequestRefused);
	}

	private ConnectionException Failed(ConnectionDefinition connection, ConnectionFailureReason reason, int? status = null)
	{
		ConnectionException failure = new(connection.Name, reason) { StatusCode = status };
		Log(connection, $"a request signed as the app failed. {failure.Message}");
		return failure;
	}

	private void Log(ConnectionDefinition connection, string problem)
	{
		if (logger is not null)
		{
			LogNoSignIn(logger, connection.Name, problem);
		}
	}

	[LoggerMessage(EventId = 2402, Level = LogLevel.Warning, Message = "The connection '{Connection}' cannot sign in as a GitHub App: {Problem}")]
	private static partial void LogNoSignIn(ILogger logger, string connection, string problem);
}
