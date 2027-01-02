// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Connections;

/// <summary>A connection could not be used.</summary>
/// <remarks>
/// <para>
/// The message holds the name of the connection, the reason, the status and the scheme of a secret reference, and nothing else: no address, no setting and no text of the service. That is why
/// the type takes no message and no inner exception. A name that breaks the rule of <see cref="ConnectionDefinition.Name"/> is not kept, since a step can be
/// given any text as a name, a pasted secret included.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "A free message or an inner exception could carry a secret.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "A free message or an inner exception could carry a secret.")]
public sealed class ConnectionException : Exception
{
	private const int MAX_SCHEME_LENGTH = 32;

	/// <summary>Initializes a new instance of the <see cref="ConnectionException"/> class.</summary>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="reason">Why the connection could not be used.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="connectionName"/> is <see langword="null"/>.</exception>
	public ConnectionException(string connectionName, ConnectionFailureReason reason)
	{
		ArgumentNullException.ThrowIfNull(connectionName);

		ConnectionName = ConnectionDefinition.IsValidName(connectionName) ? connectionName : "(invalid name)";
		Reason = reason;
	}

	/// <summary>Gets the name of the connection, or <c>(invalid name)</c> when the given text cannot be a connection name.</summary>
	public string ConnectionName { get; }

	/// <summary>Gets why the connection could not be used.</summary>
	public ConnectionFailureReason Reason { get; }

	/// <summary>Gets the HTTP status that the service answered with, or <see langword="null"/> when there is none.</summary>
	public int? StatusCode { get; init; }

	/// <summary>Gets how many pages a paged read had already taken when the request for the next one failed, or 0 when nothing was taken.</summary>
	/// <value>The number of pages read before the failing request.</value>
	public int PagesRead { get; init; }

	/// <summary>Gets the scheme of the secret reference that gave no secret, or <see langword="null"/> when none is known.</summary>
	/// <remarks>
	/// <para>
	/// Only 1 to 32 lower case ASCII letters, digits and hyphens are kept, since a mistyped value can put a secret where the scheme belongs.
	/// </para>
	/// </remarks>
	public string? SecretScheme
	{
		get;
		init => field = value is { Length: > 0 and <= MAX_SCHEME_LENGTH } && value.All(static character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-')
			? value
			: null;
	}

	/// <inheritdoc />
	public override string Message
	{
		get
		{
			string status = StatusCode is int code ? string.Create(CultureInfo.InvariantCulture, $", status {code}") : string.Empty;
			string scheme = SecretScheme is null ? string.Empty : $", secret scheme '{SecretScheme}'";
			return $"Connection '{ConnectionName}' failed: {Reason}{status}{scheme}.";
		}
	}
}
