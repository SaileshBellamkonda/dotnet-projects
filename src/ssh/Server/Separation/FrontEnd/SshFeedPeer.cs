// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>Who is at the other end of a Unix domain socket.</summary>
/// <remarks>Specification: none (GoldBull design). SO_PEERCRED of unix(7); the numbers are those of Linux.</remarks>
[SupportedOSPlatform("linux")]
internal static class SshFeedPeer
{
	private const int SOL_SOCKET = 1;
	private const int SO_PEERCRED = 17;

	/// <summary>Gets the effective user id of the peer, as it was when the connection was made.</summary>
	/// <param name="socket">The connected socket.</param>
	/// <returns>The user id.</returns>
	/// <exception cref="SocketException">Thrown when the system does not say.</exception>
	public static uint UserOf(Socket socket)
	{
		// struct ucred: the process, user and group ids.
		Span<byte> credentials = stackalloc byte[3 * sizeof(int)];

		return socket.GetRawSocketOption(SOL_SOCKET, SO_PEERCRED, credentials) == credentials.Length
			? MemoryMarshal.Read<uint>(credentials[sizeof(int)..])
			: throw new SocketException((int)SocketError.SocketError);
	}
}
