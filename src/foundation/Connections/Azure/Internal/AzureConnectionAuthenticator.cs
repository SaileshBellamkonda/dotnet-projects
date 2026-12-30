// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

using Azure.Core;

namespace GoldBull.Connections.Azure.Internal;

/// <summary>
/// Sends a Microsoft Entra ID token of the connection. One credential is kept for each connection and made again when its settings or secrets change, or
/// when the service answers 401.
/// </summary>
/// <remarks>
/// <para>
/// Azure.Identity keeps the tokens of a credential, so a new credential is how a rejected token is given up. A managed identity can still answer with the
/// same token, which the platform keeps for itself.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class AzureConnectionAuthenticator : IConnectionAuthenticator
{
	/// <summary>The kind, the value of <c>Auth:Kind</c>.</summary>
	public const string KIND = "Azure";

	private const string SCHEME = "Bearer";

	private readonly IConnectionSecrets _secrets;
	private readonly Func<AzureCredentialSettings, TokenCredential> _factory;
	private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

	/// <summary>Initializes a new instance of the <see cref="AzureConnectionAuthenticator"/> class.</summary>
	/// <param name="secrets">What the secrets of the connections are read with.</param>
	public AzureConnectionAuthenticator(IConnectionSecrets secrets)
		: this(secrets, AzureCredentials.Create)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="AzureConnectionAuthenticator"/> class with a credential factory of the caller.</summary>
	/// <param name="secrets">What the secrets of the connections are read with.</param>
	/// <param name="factory">Makes the credential of a connection.</param>
	internal AzureConnectionAuthenticator(IConnectionSecrets secrets, Func<AzureCredentialSettings, TokenCredential> factory)
	{
		ArgumentNullException.ThrowIfNull(secrets);
		ArgumentNullException.ThrowIfNull(factory);

		_secrets = secrets;
		_factory = factory;
	}

	/// <inheritdoc />
	public string Kind => KIND;

	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The text of a token service or of a certificate can quote what was sent to it.")]
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(connection);

		string scope = connection.GetRequired("Auth:Scope");
		AzureCredentialSettings settings = await ReadAsync(connection, cancellationToken).ConfigureAwait(false);
		string token;
		try
		{
			Entry entry = For(connection.Name, settings, scope);
			AccessToken got = await entry.Credential.GetTokenAsync(new TokenRequestContext([scope]), cancellationToken).ConfigureAwait(false);
			token = got.Token;
			entry.Sent = token;
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			throw Unavailable(connection);
		}

		// In a header either of these would end the line or the value
		if (token.Length == 0 || token.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0)
		{
			throw Unavailable(connection);
		}

		_ = request.Headers.Remove("Authorization");
		_ = request.Headers.TryAddWithoutValidation("Authorization", $"{SCHEME} {token}");
	}

	/// <inheritdoc />
	public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(response);
		ArgumentNullException.ThrowIfNull(connection);

		if (response.StatusCode != HttpStatusCode.Unauthorized
			|| response.RequestMessage is not { } sent
			|| !sent.Headers.NonValidated.TryGetValues("Authorization", out HeaderStringValues values))
		{
			return new(false);
		}

		// Only the credential that gave the rejected token is dropped: another request may already have got a new one
		if (_entries.TryGetValue(connection.Name, out Entry? entry) && string.Equals($"{SCHEME} {entry.Sent}", values.ToString(), StringComparison.Ordinal))
		{
			_ = _entries.TryRemove(KeyValuePair.Create(connection.Name, entry));
		}

		return new(true);
	}

	private static ConnectionException Unavailable(ConnectionDefinition connection) => new(connection.Name, ConnectionFailureReason.SecretUnavailable);

	private async ValueTask<AzureCredentialSettings> ReadAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		string named = connection.GetRequired("Auth:Credential");
		if (!Enum.TryParse(named, ignoreCase: true, out AzureCredentialKind kind) || !Enum.IsDefined(kind) || char.IsAsciiDigit(named[0]))
		{
			// The value is left out: a secret can end up under the wrong key
			throw new InvalidOperationException($"The setting 'Auth:Credential' of the connection '{connection.Name}' is not a credential form.");
		}

		bool application = kind is AzureCredentialKind.ClientSecret or AzureCredentialKind.ClientCertificate;
		return new AzureCredentialSettings(
			kind,
			application ? connection.GetRequired("Auth:TenantId") : connection.GetOptional("Auth:TenantId"),
			application ? connection.GetRequired("Auth:ClientId") : connection.GetOptional("Auth:ClientId"),
			kind is AzureCredentialKind.ClientSecret ? await RequireAsync(connection, "Auth:ClientSecret", cancellationToken).ConfigureAwait(false) : null,
			kind is AzureCredentialKind.ClientCertificate ? await RequireAsync(connection, "Auth:Certificate", cancellationToken).ConfigureAwait(false) : null,
			kind is AzureCredentialKind.ClientCertificate
				? await _secrets.ReadAsync(connection, "Auth:CertificatePassword", cancellationToken).ConfigureAwait(false)
				: null);
	}

	private async ValueTask<string> RequireAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken) =>
		await _secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false) is { Length: > 0 } value ? value : throw Unavailable(connection);

	private Entry For(string name, AzureCredentialSettings settings, string scope)
	{
		string fingerprint = Fingerprint(settings, scope);
		if (_entries.TryGetValue(name, out Entry? entry) && entry.Fingerprint == fingerprint)
		{
			return entry;
		}

		// Two first requests can each make one; the one stored last is kept, and both get tokens
		entry = new Entry(fingerprint, _factory(settings));
		_entries[name] = entry;
		return entry;
	}

	// A hash, so that no second copy of a secret stays in memory. Each part is preceded by its length, so that no two sets of parts read alike.
	private static string Fingerprint(AzureCredentialSettings settings, string scope)
	{
		string?[] parts =
			[settings.Kind.ToString(), settings.TenantId, settings.ClientId, settings.ClientSecret, settings.Certificate, settings.CertificatePassword, scope];
		StringBuilder text = new();
		foreach (string? part in parts)
		{
			_ = text.Append(CultureInfo.InvariantCulture, $"{part?.Length ?? -1}:{part}");
		}

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}

	private sealed class Entry(string fingerprint, TokenCredential credential)
	{
		public string Fingerprint { get; } = fingerprint;

		public TokenCredential Credential { get; } = credential;

		/// <summary>Gets or sets the token sent last, which is the one that an answer 401 rejects.</summary>
		public string? Sent { get; set; }
	}
}
