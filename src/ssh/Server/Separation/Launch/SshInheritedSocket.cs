// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>Takes a socket that the process inherited.</summary>
/// <remarks>
/// <para>
/// A <see cref="Socket"/> also takes a descriptor that is a pipe or a file, so what the system says it is, is looked at
/// (socket(7): SO_DOMAIN, SO_TYPE and SO_PROTOCOL).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static class SshInheritedSocket
{
	/// <summary>Takes a descriptor that has to be a stream socket of TCP or of the local machine.</summary>
	/// <param name="descriptor">The descriptor, which the socket owns from here on.</param>
	/// <returns>The socket, which is closed on execution.</returns>
	/// <exception cref="IOException">Thrown when the descriptor is not open or is something else.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned socket owns the handle.")]
	public static Socket Open(int descriptor)
	{
		SafeSocketHandle handle = new(descriptor, ownsHandle: true);
		Socket? socket = null;

		try
		{
			socket = new Socket(handle);

			bool stream = socket.SocketType == SocketType.Stream
				&& (socket.AddressFamily == AddressFamily.Unix
					|| (socket.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6 && socket.ProtocolType == ProtocolType.Tcp));

			return stream && SshSeparationNative.Control(descriptor, SshSeparationNative.F_SETFD, SshSeparationNative.FD_CLOEXEC) == 0
				? socket
				: throw new IOException("An inherited descriptor is not the socket that was expected.");
		}
		catch (Exception exception)
		{
			socket?.Dispose();
			handle.Dispose();

			if (exception is SocketException or ArgumentException)
			{
				throw new IOException("An inherited descriptor is not a socket.", exception);
			}

			throw;
		}
	}
}
