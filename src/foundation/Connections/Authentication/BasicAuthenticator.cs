// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Connections.Authentication;

/// <summary>Sends <c>Auth:UserName</c> and <c>Auth:Password</c> as Basic credentials, in UTF-8. Either may be empty, not both.</summary>
/// <param name="secrets">Resolves the two values.</param>
internal sealed class BasicAuthenticator(IConnectionSecrets secrets) : IConnectionAuthenticator
{
	/// <inheritdoc />
	public string Kind => "Basic";

	/// <inheritdoc />
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(connection);

		string? userName = await Credential.ReadAsync(secrets, connection, "Auth:UserName", cancellationToken).ConfigureAwait(false);
		string? password = await Credential.ReadAsync(secrets, connection, "Auth:Password", cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrEmpty(userName) && string.IsNullOrEmpty(password))
		{
			throw Credential.Unavailable(connection);
		}

		Credential.SetAuthorization(request, "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{password}")));
	}

	/// <inheritdoc />
	public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
		ValueTask.FromResult(false);
}
