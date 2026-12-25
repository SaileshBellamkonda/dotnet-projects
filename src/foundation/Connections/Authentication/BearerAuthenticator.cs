// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Authentication;

/// <summary>Sends the token of <c>Auth:Token</c> as a bearer token.</summary>
/// <param name="secrets">Resolves the token.</param>
internal sealed class BearerAuthenticator(IConnectionSecrets secrets) : IConnectionAuthenticator
{
	/// <inheritdoc />
	public string Kind => "Bearer";

	/// <inheritdoc />
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(connection);

		Credential.SetAuthorization(request, "Bearer", await Credential.RequireAsync(secrets, connection, "Auth:Token", cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
		ValueTask.FromResult(false);
}
