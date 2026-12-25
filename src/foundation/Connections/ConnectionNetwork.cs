// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Connections.Authentication;
using GoldBull.Http;

namespace GoldBull.Connections;

/// <summary>Reads the <c>Network</c> settings of a connection into the options of the outbound address guard.</summary>
internal static class ConnectionNetwork
{
	/// <summary>Reads the settings, with the credentials of the proxy.</summary>
	/// <param name="secrets">Resolves the credentials.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A token that cancels the work.</param>
	/// <returns>The options.</returns>
	/// <exception cref="ConnectionException">
	/// Thrown when a proxy is named without <c>Network:ProxyEnforcesAddressPolicy</c> or is not an absolute http or https address, or a credential of
	/// it cannot be used.
	/// </exception>
	public static async ValueTask<OutboundAddressGuardOptions> ReadAsync(
		IConnectionSecrets secrets, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		OutboundAddressGuardOptions options = new()
		{
			AllowPrivate = connection.GetBoolean("Network:AllowPrivate"),
			AllowLoopback = connection.GetBoolean("Network:AllowLoopback"),
		};
		if (connection.GetOptional("Network:Proxy") is not { Length: > 0 } proxy)
		{
			return options;
		}

		// The proxy resolves the target name, so the guard is only as good as the rules of the proxy
		if (!connection.GetBoolean("Network:ProxyEnforcesAddressPolicy")
			|| !Uri.TryCreate(proxy, UriKind.Absolute, out Uri? address)
			|| (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
		{
			throw new ConnectionException(connection.Name, ConnectionFailureReason.RequestRefused);
		}

		options.Proxy = address;
		options.ProxyEnforcesAddressPolicy = true;

		string? userName = await Credential.ReadAsync(secrets, connection, "Network:ProxyUserName", cancellationToken).ConfigureAwait(false);
		string? password = await Credential.ReadAsync(secrets, connection, "Network:ProxyPassword", cancellationToken).ConfigureAwait(false);
		if (userName is not null || password is not null)
		{
			options.ProxyCredentials = new NetworkCredential(userName, password);
		}

		return options;
	}
}
