// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>
/// The authentication kind <c>GitHubApp</c>: a connection signs in as an installation of a GitHub App. The settings are <c>Auth:AppId</c>,
/// <c>Auth:InstallationId</c> and <c>Auth:PrivateKey</c>, the last one a <c>secret:</c> reference to the key as PEM.
/// </summary>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="clock">Gives the time, or <see langword="null"/> for that of the system.</param>
/// <param name="logger">Where it is logged why a connection cannot sign in, if anywhere.</param>
/// <remarks>
/// The installation token of a connection is kept until five minutes before it expires, and asked for again when a request is answered with 401. A
/// connection whose app, installation, key or address changes gets a token of its own.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class GitHubAppAuthenticator(
	IConnectionSecrets secrets, TimeProvider? clock = null, ILogger<GitHubAppAuthenticator>? logger = null) : IConnectionAuthenticator
{
	/// <summary>The value of the <c>Auth:Kind</c> setting.</summary>
	public const string KIND = "GitHubApp";

	private const string SCHEME = "Bearer";

	private static readonly TimeSpan s_renewBefore = TimeSpan.FromMinutes(5);

	private readonly TimeProvider _clock = clock ?? TimeProvider.System;

	private readonly GitHubAppExchange _exchange = new(secrets, clock ?? TimeProvider.System, logger);

	private readonly ConcurrentDictionary<string, Installation> _installations = new(StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc />
	public string Kind => KIND;

	/// <inheritdoc />
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(connection);

		string token = await TokenAsync(connection, rejected: null, cancellationToken).ConfigureAwait(false);
		request.Headers.Authorization = new AuthenticationHeaderValue(SCHEME, token);
	}

	/// <inheritdoc />
	public async ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(response);
		ArgumentNullException.ThrowIfNull(connection);

		if (response.StatusCode != HttpStatusCode.Unauthorized
			|| response.RequestMessage?.Headers.Authorization is not { Scheme: SCHEME, Parameter: { } sent })
		{
			return false;
		}

		_ = await TokenAsync(connection, sent, cancellationToken).ConfigureAwait(false);
		return true;
	}

	// The identity is kept as a hash, so that no second copy of the key stays in memory
	private static string Identity(GitHubAppSettings settings)
	{
		StringBuilder text = new();
		foreach (string part in (string[])[settings.BaseAddress.AbsoluteUri, settings.AppId, settings.InstallationId, settings.PrivateKey])
		{
			// Each part is preceded by its length, so that no two sets of parts read alike
			_ = text.Append(CultureInfo.InvariantCulture, $"{part.Length}:{part}");
		}

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}

	private async ValueTask<string> TokenAsync(ConnectionDefinition connection, string? rejected, CancellationToken cancellationToken)
	{
		GitHubAppSettings settings = await _exchange.ReadSettingsAsync(connection, cancellationToken).ConfigureAwait(false);
		string identity = Identity(settings);
		Installation installation = _installations.GetOrAdd(connection.Name, static _ => new Installation());
		if (Usable(installation.Token, identity, rejected) is { } kept)
		{
			return kept;
		}

		// One exchange at a time: the requests that waited take its token
		await installation.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (Usable(installation.Token, identity, rejected) is { } shared)
			{
				return shared;
			}

			(string token, DateTimeOffset expiresAt) = await _exchange.ExchangeAsync(connection, settings, cancellationToken).ConfigureAwait(false);
			installation.Token = new Issued(identity, token, expiresAt - s_renewBefore);
			return token;
		}
		finally
		{
			_ = installation.Gate.Release();
		}
	}

	private string? Usable(Issued? issued, string identity, string? rejected)
		=> issued is not null && issued.Identity == identity && issued.Token != rejected && _clock.GetUtcNow() < issued.RenewAt ? issued.Token : null;

	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A SemaphoreSlim whose wait handle is never taken holds nothing to release.")]
	private sealed class Installation
	{
		private volatile Issued? _token;

		public SemaphoreSlim Gate { get; } = new(1, 1);

		public Issued? Token
		{
			get => _token;
			set => _token = value;
		}
	}

	// Not a record: the generated text form would print the token
	private sealed class Issued(string identity, string token, DateTimeOffset renewAt)
	{
		public string Identity { get; } = identity;

		public string Token { get; } = token;

		public DateTimeOffset RenewAt { get; } = renewAt;
	}
}
