// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Refuses a server to listen on a port below 1024 for a user that is not listed in
/// <see cref="SshTcpForwardingOptions.PrivilegedPortUsers"/>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 7.1.
/// </para>
/// <para>
/// The RFC asks that privileged ports be forwarded for privileged users only and names neither. That the ports below
/// 1024 are the privileged ones, and that the listed users are the privileged ones, is GoldBull design.
/// </para>
/// </remarks>
internal sealed class SshTcpPrivilegedPortPolicy(IOptionsMonitor<SshTcpForwardingOptions> options, string optionsName) : ISshForwardingRestriction
{
	internal const string NAME = "tcpip-privileged-ports";

	private const int FIRST_UNPRIVILEGED_PORT = 1024;

	public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default)
	{
		bool refused = context.Operation == SshForwardingOperation.Listen
			&& context.ProtocolName == SshTcpForwardingProtocol.PROTOCOL_NAME
			&& context.Endpoint.Port is > 0 and < FIRST_UNPRIVILEGED_PORT
			&& !options.Get(optionsName).PrivilegedPortUsers.Contains(context.Connection.UserName ?? string.Empty);

		return ValueTask.FromResult(refused ? SshForwardingDecision.Deny : SshForwardingDecision.Abstain);
	}
}
