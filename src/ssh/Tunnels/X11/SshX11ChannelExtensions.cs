// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>
/// X11 forwarding of one session channel.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
public static class SshX11ChannelExtensions
{
	private const int COOKIE_LENGTH = 16;

	/// <summary>
	/// Asks the server to forward the connections of X programs of this session to a display, before the shell or
	/// command of the session is started.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The server is given a random cookie of its own, never the display's. A program that shows that cookie reaches the
	/// display with the display's cookie put in its place; any other is closed. Forwarding ends when the session channel
	/// closes; programs that are connected by then stay connected.
	/// </para>
	/// </remarks>
	/// <param name="session">A session channel of a client that has X11 forwarding added.</param>
	/// <param name="display">
	/// The display that the programs are connected to. All sessions of one connection pass the same instance.
	/// </param>
	/// <param name="singleConnection">Whether only the first connection is served.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the server refuses.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown on a server's channel, and when another session of the connection forwards another display.
	/// </exception>
	public static async ValueTask<bool> RequestX11ForwardingAsync(
		this ISshChannel session,
		ISshX11Display display,
		bool singleConnection = false,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(display);

		if (session.Connection.IsServer)
		{
			throw new InvalidOperationException("A client asks for X11 forwarding.");
		}

		byte[] cookie = RandomNumberGenerator.GetBytes(COOKIE_LENGTH);
		SshX11ClientForwarding forwarding = SshX11ClientForwarding.Of(session.Connection);

		// Recorded before the request goes out: the server may open a channel as soon as it has said yes.
		SshX11ClientForwarding.Asked asked = forwarding.Add(session, display, cookie, singleConnection);
		bool accepted = false;

		try
		{
			SshRequest request = new(
				SshX11Names.REQUEST,
				Encode(singleConnection, display.AuthenticationProtocol, Convert.ToHexStringLower(cookie), checked((uint)display.Screen)),
				WantReply: true);
			accepted = await session.SendRequestAsync(request, cancellationToken).ConfigureAwait(false);

			return accepted;
		}
		finally
		{
			if (!accepted)
			{
				forwarding.Remove(asked);
			}
		}
	}

	/// <summary>Gets the display a server listens on for the programs of a session.</summary>
	/// <remarks>
	/// <para>
	/// The <c>DISPLAY</c> variable of the session's program names the display. The X programs also need the cookie, which
	/// no variable carries: whoever starts them puts it into the authority file they read. This library does not write
	/// that file.
	/// </para>
	/// </remarks>
	/// <param name="session">A session channel of a server.</param>
	/// <returns>The display, or <see langword="null"/> when the client of the session asked for none.</returns>
	public static SshX11ForwardedDisplay? GetX11Forwarding(this ISshChannel session)
	{
		ArgumentNullException.ThrowIfNull(session);

		return SshX11ServerSession.DisplayOf(session);
	}

	private static byte[] Encode(bool singleConnection, string protocol, string cookie, uint screen)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteBoolean(singleConnection);
		writer.WriteString(protocol);
		writer.WriteString(cookie);
		writer.WriteUInt32(screen);

		return data.WrittenSpan.ToArray();
	}
}
