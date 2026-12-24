// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// The verb that adds TCP forwarding to a client or a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7.
/// </para>
/// </remarks>
public static class SshTcpForwardingBuilderExtensions
{
	/// <summary>Adds the TCP forwarding protocol, connector and listener factory.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes the settings; <see langword="null"/> keeps the defaults.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope or the owner is <see langword="null"/>, or the owner is blank.</exception>
	/// <remarks>
	/// <para>
	/// A server then serves <c>direct-tcpip</c> and <c>tcpip-forward</c> as far as its forwarding policies allow, and
	/// without a policy it refuses both. It listens on a port below 1024 only for the users in
	/// <see cref="SshTcpForwardingOptions.PrivilegedPortUsers"/>, which a policy named <c>tcpip-privileged-ports</c>
	/// sees to. A client and a server of one name each have their own settings, and settings bound under the name of
	/// the builder alone reach neither. A client accepts <c>forwarded-tcpip</c> channels for the forwardings its
	/// application asked for, and refuses <c>direct-tcpip</c> and <c>tcpip-forward</c> from the server. Each of the
	/// three parts can be replaced on its own with the verbs of forwarding.
	/// </para>
	/// </remarks>
	public static ISshForwardingBuilder AddTcpForwarding(this ISshForwardingBuilder scope, string owner, Action<SshTcpForwardingOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		scope.AddForwardingProtocol(owner, new SshTcpForwardingProtocol())
			.AddForwardingConnector(
				owner,
				SshTcpForwardingProtocol.PROTOCOL_NAME,
				static provider => new SshTcpForwardingConnector(provider.GetService<ILogger<SshTcpForwardingConnector>>()))
			.AddForwardingListenerFactory(owner, new SshTcpForwardingListenerFactory());

		// Only a server asks who may listen, so a grant made to a client of the same name must not reach it.
		string optionsName = SettingsName(scope.Name, "server");
		scope.AddForwardingPolicy(
			owner,
			SshTcpPrivilegedPortPolicy.NAME,
			provider => new SshTcpPrivilegedPortPolicy(provider.GetRequiredService<IOptionsMonitor<SshTcpForwardingOptions>>(), optionsName));

		if (configure is not null)
		{
			if (scope.Role != SshBuilderRole.Client)
			{
				scope.Services.Configure(optionsName, configure);
			}

			if (scope.Role != SshBuilderRole.Server)
			{
				scope.Services.Configure(SettingsName(scope.Name, "client"), configure);
			}
		}

		return scope;
	}

	private static string SettingsName(string? name, string side) => $"{name ?? Options.DefaultName}#{side}";
}
