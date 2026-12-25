// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Authentication;

/// <summary>The authenticators by their kind, the value of <c>Auth:Kind</c>, compared without case.</summary>
internal sealed class ConnectionAuthenticators
{
	private readonly Dictionary<string, IConnectionAuthenticator> _authenticators = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Initializes a new instance of the <see cref="ConnectionAuthenticators"/> class.</summary>
	/// <param name="secrets">What the built-in kinds read their secrets with.</param>
	/// <param name="tokens">Where the OAuth2 kind gets its tokens.</param>
	/// <param name="added">The authenticators of the host; each replaces the built-in one of its kind.</param>
	/// <exception cref="InvalidOperationException">Thrown when two authenticators of the host have one kind.</exception>
	public ConnectionAuthenticators(IConnectionSecrets secrets, ConnectionAccessTokenProvider tokens, IEnumerable<IConnectionAuthenticator> added)
	{
		foreach (IConnectionAuthenticator authenticator in added)
		{
			if (!_authenticators.TryAdd(authenticator.Kind, authenticator))
			{
				throw new InvalidOperationException($"Two connection authenticators answer to the kind '{authenticator.Kind}'.");
			}
		}

		foreach (IConnectionAuthenticator builtIn in (IConnectionAuthenticator[])
			[new ApiKeyAuthenticator(secrets), new BasicAuthenticator(secrets), new BearerAuthenticator(secrets), new OAuth2Authenticator(tokens)])
		{
			_ = _authenticators.TryAdd(builtIn.Kind, builtIn);
		}
	}

	/// <summary>Whether an authenticator has the kind.</summary>
	/// <param name="kind">The kind.</param>
	/// <returns><see langword="true"/> when one has it.</returns>
	public bool Has(string kind) => _authenticators.ContainsKey(kind);

	/// <summary>Gets the authenticator of a connection.</summary>
	/// <param name="connection">The connection.</param>
	/// <returns>The authenticator, or <see langword="null"/> when the connection names no kind and so sends no credentials.</returns>
	/// <exception cref="ConnectionException">Thrown when no authenticator has the kind that the connection names.</exception>
	public IConnectionAuthenticator? For(ConnectionDefinition connection)
	{
		ArgumentNullException.ThrowIfNull(connection);

		if (connection.GetOptional("Auth:Kind") is not { } kind)
		{
			return null;
		}

		return _authenticators.TryGetValue(kind, out IConnectionAuthenticator? authenticator)
			? authenticator
			: throw new ConnectionException(connection.Name, ConnectionFailureReason.UnknownAuthentication);
	}
}
