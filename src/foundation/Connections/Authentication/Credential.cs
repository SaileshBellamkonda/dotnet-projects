// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Authentication;

/// <summary>Reads the secrets that authenticate a request and refuses one that could break out of where it is written.</summary>
internal static class Credential
{
	/// <summary>Reads a secret that may be absent.</summary>
	/// <param name="secrets">Resolves the value.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The secret, or <see langword="null"/> when the connection has no such setting.</returns>
	/// <exception cref="ConnectionException">Thrown when the secret cannot be read or holds a character of <see cref="Whole"/>.</exception>
	public static async ValueTask<string?> ReadAsync(IConnectionSecrets secrets, ConnectionDefinition connection, string key, CancellationToken cancellationToken)
	{
		string? value = await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false);
		return value is null ? null : Whole(connection, value);
	}

	/// <summary>Reads a secret that has to be there.</summary>
	/// <param name="secrets">Resolves the value.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="key">The key of the setting.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The secret.</returns>
	/// <exception cref="ConnectionException">Thrown when the secret is absent, empty, cannot be read or holds a character of <see cref="Whole"/>.</exception>
	public static async ValueTask<string> RequireAsync(IConnectionSecrets secrets, ConnectionDefinition connection, string key, CancellationToken cancellationToken) =>
		await ReadAsync(secrets, connection, key, cancellationToken).ConfigureAwait(false) is { Length: > 0 } value ? value : throw Unavailable(connection);

	/// <summary>Refuses a value that holds CR, LF or NUL: in a header they end the line or the value.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="value">The secret or token.</param>
	/// <returns><paramref name="value"/> itself.</returns>
	/// <exception cref="ConnectionException">Thrown when the value holds one of the three. The value is in no part of the exception.</exception>
	public static string Whole(ConnectionDefinition connection, string value) =>
		value.AsSpan().IndexOfAny('\r', '\n', '\0') < 0 ? value : throw Unavailable(connection);

	/// <summary>The failure for a secret that cannot be used.</summary>
	/// <param name="connection">The connection.</param>
	/// <returns>The exception.</returns>
	public static ConnectionException Unavailable(ConnectionDefinition connection) => new(connection.Name, ConnectionFailureReason.SecretUnavailable);

	/// <summary>Puts the <c>Authorization</c> header on a request, in place of one that is there.</summary>
	/// <param name="request">The request.</param>
	/// <param name="scheme">The authentication scheme.</param>
	/// <param name="value">The credentials.</param>
	/// <remarks>The header is not parsed: the parser puts a value it refuses into the message of its exception.</remarks>
	public static void SetAuthorization(HttpRequestMessage request, string scheme, string value)
	{
		_ = request.Headers.Remove("Authorization");
		_ = request.Headers.TryAddWithoutValidation("Authorization", $"{scheme} {value}");
	}
}
