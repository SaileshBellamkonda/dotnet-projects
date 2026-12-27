#nullable enable

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Berth.Runtimes.Nerdctl;

/// <summary>
/// Chooses the host ports of the containers that <c>nerdctl</c> publishes without one.
/// </summary>
/// <remarks>
/// <para>
/// <c>nerdctl</c> chooses such a port when it creates the container: the first one from 49153 that nothing listens on and
/// that no NAT rule names. The rule of a container exists only once the container has started, so two containers created
/// before either starts get the same port, and connections to it reach only one of them.
/// </para>
/// <para>
/// The ports come from the operating system instead, and one that was given out is not given out again in this process.
/// </para>
/// </remarks>
internal static class NerdctlHostPorts
{
	private static readonly ConcurrentDictionary<(ProtocolType Protocol, int Port), byte> Given = new();

	/// <summary>
	/// Gets a free host port that this process has not given out before.
	/// </summary>
	/// <param name="protocol">The protocol of the port, <see cref="ProtocolType.Tcp" /> or <see cref="ProtocolType.Udp" />.</param>
	/// <returns>The port.</returns>
	public static int Next(ProtocolType protocol)
	{
		SocketType type = protocol == ProtocolType.Udp ? SocketType.Dgram : SocketType.Stream;

		while (true)
		{
			// Free for both IP versions, where the machine has both.
			using Socket socket = Socket.OSSupportsIPv6
				? new Socket(AddressFamily.InterNetworkV6, type, protocol) { DualMode = true }
				: new Socket(AddressFamily.InterNetwork, type, protocol);

			socket.Bind(new IPEndPoint(Socket.OSSupportsIPv6 ? IPAddress.IPv6Any : IPAddress.Any, 0));

			int port = ((IPEndPoint)socket.LocalEndPoint!).Port;

			if (Given.TryAdd((protocol, port), 0))
			{
				return port;
			}
		}
	}
}
