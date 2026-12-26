// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Agent;

/// <summary>Agent forwarding of a session on a server with operating system accounts.</summary>
/// <remarks>Specification: RFC 9987 section 7.</remarks>
internal sealed class SshAgentAccountForwarding(string requestName, string channelType, SshAgentForwardingOptions options)
	: ISshAccountForwarding
{
	public string RequestName => requestName;

	public string ProtocolName => SshAgentListenerFactory.PROTOCOL_NAME;

	public bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request)
	{
		request = new SshAccountForwardingRequest
		{
			Binding = new SshForwardingEndpoint(string.Empty, 0),
			ChannelType = channelType,
			MaximumChannels = options.MaximumChannels,
			Variables = static binding => new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[SshAgentEnvironmentSource.VARIABLE] = binding.Address,
			},
			OpenData = static _ => [],
		};

		return true;
	}
}
