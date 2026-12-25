// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Adds the credentials of one authentication kind to the requests of a connection.</summary>
public interface IConnectionAuthenticator
{
	/// <summary>Gets the authentication kind, the value of the <c>Auth:Kind</c> setting.</summary>
	string Kind { get; }

	/// <summary>Authenticates one attempt of a request.</summary>
	/// <param name="request">The request with its final method, address, headers and body.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>A task that completes when the request carries the credentials.</returns>
	ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken);

	/// <summary>Reacts to an answer that did not accept the credentials.</summary>
	/// <param name="response">The answer of the service.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns><see langword="true"/> when another attempt is worth sending, such as after dropping a cached token.</returns>
	ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken);
}
