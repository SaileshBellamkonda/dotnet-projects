// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>What a connection of type <c>rabbitmq</c> says about its broker, with the secret references read.</summary>
/// <remarks>Not a record: the text of a record would hold the password.</remarks>
internal sealed class RabbitMqConnectionSettings
{
	/// <summary>Gets the broker.</summary>
	public required string Host { get; init; }

	/// <summary>Gets the port.</summary>
	public required int Port { get; init; }

	/// <summary>Gets the virtual host.</summary>
	public required string VirtualHost { get; init; }

	/// <summary>Gets whether the connection uses TLS.</summary>
	public required bool Tls { get; init; }

	/// <summary>Gets the user name.</summary>
	public required string UserName { get; init; }

	/// <summary>Gets the password.</summary>
	public required string Password { get; init; }

	/// <summary>Says whether a link opened with other settings still matches these.</summary>
	/// <param name="other">The settings the link was opened with.</param>
	/// <returns><see langword="true"/> when every value is the same.</returns>
	public bool SameAs(RabbitMqConnectionSettings? other)
		=> other is not null
			&& (Host, Port, VirtualHost, Tls, UserName, Password) == (other.Host, other.Port, other.VirtualHost, other.Tls, other.UserName, other.Password);
}
