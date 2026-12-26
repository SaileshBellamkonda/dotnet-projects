// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>X11 forwarding of a session on a server with operating system accounts.</summary>
/// <remarks>
/// <para>
/// The programs of the session get the name of the display. The cookie of the client is not handed to them: a program that
/// connects has to present it, and the host puts it into the authority file of the account.
/// </para>
/// <para>Specification: RFC 4254 section 6.3.</para>
/// </remarks>
internal sealed class SshX11AccountForwarding : ISshAccountForwarding
{
	public string RequestName => SshX11Names.REQUEST;

	public string ProtocolName => SshX11ListenerFactory.PROTOCOL_NAME;

	public bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request)
	{
		if (!SshX11RequestHandler.TryRead(data.Span, out SshX11RequestHandler.Asked asked))
		{
			request = null;

			return false;
		}

		request = new SshAccountForwardingRequest
		{
			Binding = new SshForwardingEndpoint("127.0.0.1", 0),
			ChannelType = SshX11Names.CHANNEL,
			SingleConnection = asked.SingleConnection,
			Variables = binding => new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[SshX11EnvironmentSource.VARIABLE] = SshX11ServerSession.DisplayName(binding, asked.Screen),
			},
			OpenData = static originator =>
			{
				ArrayBufferWriter<byte> open = new();
				SshX11ServerSession.WriteOriginator(open, originator);

				return open.WrittenSpan.ToArray();
			},
		};

		return true;
	}
}
