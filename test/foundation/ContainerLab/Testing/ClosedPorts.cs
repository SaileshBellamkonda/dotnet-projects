// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.ContainerLab.Testing;

/// <summary>
/// Hands out loopback ports that stay closed for as long as the test process runs: a connection to one is refused, and no other socket of the machine can bind it.
/// </summary>
/// <remarks>
/// <para>
/// A port that was reserved with a listener and then released is not closed for long. The scripted servers, and every other test listener of the process, ask the operating system for a port, and the operating system hands a just
/// released port out again (measured: sixty-four reserve-and-release calls in a row returned sixty-three different ports); a test that connects to the port it believes closed then reaches somebody else's server, which accepts where a
/// refusal is expected.
/// </para>
/// <para>
/// So the port is not released. <see cref="Reserve"/> binds a socket (on the loopback interface, on every interface on Windows) to a port the operating system chose, never calls listen and keeps the socket until the process ends (a handful of sockets per run). A bound socket that does not
/// listen answers a connection with a reset, so the connection is refused at once. The socket must not allow address reuse, and .NET decides that itself: it sets address reuse on every socket it binds on Unix, whatever was set before
/// the bind (measured on Linux: with the option, or the exclusive-address option, set before the bind, a second default listener still took the port), so the option is turned off after the bind. Then no second socket can listen on
/// the port, a bind to port zero is never offered it, and a bind to the port from a listener on every interface or a dual-stack one fails as well; the tests of this helper pin each of these.
/// </para>
/// </remarks>
internal static class ClosedPorts
{
	private static readonly Lock _gate = new();

	private static readonly List<Socket> _held = [];

	private static bool _hooked;

	/// <summary>Reserves a loopback port that nothing listens on and nothing else can bind, and holds it until the process ends.</summary>
	/// <returns>The port.</returns>
	/// <exception cref="SocketException">The operating system could not bind a socket.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The socket is held for the life of the process on purpose and disposed when the process exits.")]
	public static int Reserve()
	{
		// Windows lets a listener on every interface take a port that is held on the loopback interface only, so there the
		// socket holds it on every interface, of both address families where the system has IPv6, for its own use.
		bool windows = OperatingSystem.IsWindows();
		bool dual = windows && Socket.OSSupportsIPv6;
		Socket socket = new(dual ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		try
		{
			if (dual)
			{
				socket.DualMode = true;
			}

			if (windows)
			{
				socket.ExclusiveAddressUse = true;
			}

			socket.Bind(new IPEndPoint(windows ? dual ? IPAddress.IPv6Any : IPAddress.Any : IPAddress.Loopback, 0));

			// After the bind: .NET sets address reuse while it binds on Unix (see the remarks of the class).
			if (!windows)
			{
				socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, false);
			}

			int port = ((IPEndPoint)socket.LocalEndPoint!).Port;
			lock (_gate)
			{
				_held.Add(socket);
				if (!_hooked)
				{
					_hooked = true;
					AppDomain.CurrentDomain.ProcessExit += static (_, _) => ReleaseAll();
				}
			}

			return port;
		}
		catch
		{
			socket.Dispose();
			throw;
		}
	}

	private static void ReleaseAll()
	{
		lock (_gate)
		{
			foreach (Socket socket in _held)
			{
				socket.Dispose();
			}

			_held.Clear();
		}
	}
}
