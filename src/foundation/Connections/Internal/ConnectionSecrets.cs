// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Connections.Internal;

/// <summary>Reads setting values of a connection, following secret references. Nothing it resolves is kept.</summary>
internal sealed class ConnectionSecrets : IConnectionSecrets
{
	private const string MARKER = "secret:";

	private const int MAX_SCHEME_LENGTH = 32;

	private readonly Dictionary<string, ISecretResolver> _resolvers = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Initializes a new instance of the <see cref="ConnectionSecrets"/> class.</summary>
	/// <param name="configuration">The configuration that the built in resolvers read.</param>
	/// <param name="added">The resolvers of the host, each of which serves its scheme instead of a built in one.</param>
	/// <exception cref="InvalidOperationException">Two resolvers of the host answer to one scheme.</exception>
	public ConnectionSecrets(IConfiguration configuration, IEnumerable<ISecretResolver> added)
	{
		foreach (ISecretResolver resolver in added)
		{
			if (!_resolvers.TryAdd(resolver.Scheme, resolver))
			{
				throw new InvalidOperationException($"Two secret resolvers answer to the scheme '{resolver.Scheme}'.");
			}
		}

		foreach (ISecretResolver builtIn in (ISecretResolver[])[new EnvironmentSecretResolver(), new ConfigurationSecretResolver(configuration), new FileSecretResolver(configuration)])
		{
			_ = _resolvers.TryAdd(builtIn.Scheme, builtIn);
		}
	}

	/// <inheritdoc />
	public async ValueTask<string?> ReadAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(key);

		if (!connection.Settings.TryGetValue(key, out string? value))
		{
			return null;
		}

		if (!value.StartsWith(MARKER, StringComparison.Ordinal))
		{
			return value;
		}

		// Meant as a reference, so a broken one is refused instead of being sent to a service as it is
		int end = value.IndexOf(':', MARKER.Length);
		string scheme = end < 0 ? string.Empty : value[MARKER.Length..end];
		return end >= 0 && end < value.Length - 1 && IsScheme(scheme)
			? await ResolveAsync(connection.Name, scheme, value[(end + 1)..], cancellationToken).ConfigureAwait(false)
			: throw Unavailable(connection.Name, scheme);
	}

	/// <inheritdoc />
	public async ValueTask<IReadOnlyList<string>> ReadRotatingAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
	{
		string? current = await ReadAsync(connection, key, cancellationToken).ConfigureAwait(false);
		if (current is null)
		{
			return [];
		}

		// The previous value of "Auth:ClientSecret" is "Auth:PreviousClientSecret"
		string previousKey = key.Insert(key.LastIndexOf(':') + 1, "Previous");
		string? previous = await ReadAsync(connection, previousKey, cancellationToken).ConfigureAwait(false);
		return previous is null ? [current] : [current, previous];
	}

	// The schemes of the NetTiller decoders: a letter first, then letters, digits or hyphens.
	private static bool IsScheme(string name) =>
		name.Length is > 0 and <= MAX_SCHEME_LENGTH && char.IsAsciiLetter(name[0]) && name.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-');

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The exception of a resolver can quote the reference, so none of them goes on.")]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "A scheme is written in lower case.")]
	private async ValueTask<string> ResolveAsync(string connectionName, string scheme, string reference, CancellationToken cancellationToken)
	{
		if (_resolvers.TryGetValue(scheme, out ISecretResolver? resolver))
		{
			try
			{
				string? secret = await resolver.ResolveAsync(reference, cancellationToken).ConfigureAwait(false);
				if (!string.IsNullOrEmpty(secret))
				{
					return secret;
				}
			}
			catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
			{
				// Refused below, without the exception
			}
		}

		// A scheme that a resolver has is known to be one, however it was written. Any other text is named only the exception keeps it.
		throw Unavailable(connectionName, resolver is null ? scheme : resolver.Scheme.ToLowerInvariant());
	}

	// The exception keeps the scheme only when it looks like one.
	private static ConnectionException Unavailable(string connectionName, string scheme) =>
		new(connectionName, ConnectionFailureReason.SecretUnavailable) { SecretScheme = scheme };
}
