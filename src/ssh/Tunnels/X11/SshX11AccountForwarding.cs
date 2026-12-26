// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using GoldBull.Ssh.Server.Accounts;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>X11 forwarding of a session on a server with operating system accounts.</summary>
/// <remarks>
/// <para>
/// The programs of the session get the name of the display, and an authority file that holds the cookie of the client's
/// request. The display listens on the loopback address, which every user of the machine can reach, so a connection is
/// taken only once it presented that cookie.
/// </para>
/// <para>Specification: RFC 4254 section 6.3; X Window System Protocol, "Connection Setup".</para>
/// </remarks>
internal sealed class SshX11AccountForwarding(TimeProvider time, SshX11ForwardingOptions options) : ISshAccountForwarding
{
	public string RequestName => SshX11Names.REQUEST;

	public string ProtocolName => SshX11ListenerFactory.PROTOCOL_NAME;

	public bool TryRead(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out SshAccountForwardingRequest? request)
	{
		if (!SshX11RequestHandler.TryRead(data.Span, out SshX11RequestHandler.Asked asked)
			// Written into the authority file through the command language of xauth, which spaces and quotes would change.
			|| !asked.Protocol.All(static letter => char.IsAsciiLetterOrDigit(letter) || letter is '-' or '_' or '.'))
		{
			request = null;

			return false;
		}

		request = new SshAccountForwardingRequest
		{
			Binding = new SshForwardingEndpoint("127.0.0.1", 0),
			ChannelType = SshX11Names.CHANNEL,
			IsAnswer = static binding => binding.Address == "127.0.0.1" && binding.Port is >= SshX11Names.FIRST_PORT and <= ushort.MaxValue,
			Authority = new SshAccountDisplayAuthority
			{
				Protocol = asked.Protocol,
				Cookie = asked.Cookie,
				Program = options.XauthPath,
				// X libraries look for a display of the loopback address under the local transport too: xauth(1).
				Names = static binding =>
				[
					string.Create(CultureInfo.InvariantCulture, $"{binding.Address}:{binding.Port - SshX11Names.FIRST_PORT}"),
					string.Create(CultureInfo.InvariantCulture, $"unix:{binding.Port - SshX11Names.FIRST_PORT}"),
				],
			},
			Admit = listener => new SshX11AdmittingListener(listener, asked.Protocol, asked.Cookie, asked.SingleConnection, time),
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
