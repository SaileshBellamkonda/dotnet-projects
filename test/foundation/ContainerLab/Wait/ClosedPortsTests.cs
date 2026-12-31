// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// The loopback ports the tests connect to as "closed": nothing may answer on such a port for as long as the test process runs, including a server that another test of the same process starts at that moment. The servers of the tests
/// (the scripted SSH and Telnet servers, the fake SMTP server, Kestrel) bind with a default listener, so the second binder of every check here is a default <see cref="TcpListener"/> or <see cref="Socket"/> (no exclusive address use), the way a server binds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ClosedPortsTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static void ListenLikeAServer(bool viaSocket, IPAddress address, int port)
	{
		if (viaSocket)
		{
			using Socket socket = new(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
			socket.Bind(new IPEndPoint(address, port));
			socket.Listen(1);
			return;
		}

		using TcpListener listener = new(address, port);
		listener.Start();
	}

	// Windows reports a port that another socket holds for itself as in use or as access denied.
	private static void AssertPortTaken(SocketException failure)
		=> Assert.True(
			failure.SocketErrorCode == SocketError.AddressAlreadyInUse || (OperatingSystem.IsWindows() && failure.SocketErrorCode == SocketError.AccessDenied),
			failure.SocketErrorCode.ToString());

	/// <summary>
	/// Verifies that a server which binds the returned port the way the scripted servers bind (a default listener on the loopback interface or on every interface, or a default socket) cannot: the bind fails with an address-in-use error.
	/// Without the hold the port is free as soon as the helper returns, which is the window in which another test of the process takes it.
	/// </summary>
	/// <param name="viaSocket"><see langword="true"/> to bind a <see cref="Socket"/> and call listen, <see langword="false"/> to start a <see cref="TcpListener"/>.</param>
	/// <param name="anyAddress"><see langword="true"/> to bind every interface, <see langword="false"/> to bind the loopback interface only.</param>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void Reserve_WhenAServerBindsThePortAfterwards_TheBindFails(bool viaSocket, bool anyAddress)
	{
		// Arrange
		int port = ClosedPorts.Reserve();
		IPAddress address = anyAddress ? IPAddress.Any : IPAddress.Loopback;

		// Act
		SocketException failure = Assert.Throws<SocketException>(() => ListenLikeAServer(viaSocket, address, port));

		// Assert
		AssertPortTaken(failure);
	}

	/// <summary>
	/// Verifies that a dual-stack server (the way a host that listens on "localhost" for both address families binds) cannot take the returned port either.
	/// </summary>
	[Fact]
	public void Reserve_WhenADualStackServerBindsThePortAfterwards_TheBindFails()
	{
		// Arrange
		Assert.SkipUnless(Socket.OSSupportsIPv6, "The operating system has no IPv6.");
		int port = ClosedPorts.Reserve();

		// Act
		SocketException failure = Assert.Throws<SocketException>(() =>
		{
			using Socket socket = new(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp) { DualMode = true };
			socket.Bind(new IPEndPoint(IPAddress.IPv6Any, port));
			socket.Listen(1);
		});

		// Assert
		AssertPortTaken(failure);
	}

	/// <summary>
	/// Verifies that a connection to the returned port is refused at once (the operating system answers with a reset), so that a client reports a connect failure and not a timeout.
	/// </summary>
	[Fact]
	public async Task Reserve_WhenAClientConnects_TheConnectionIsRefused()
	{
		// Arrange
		int port = ClosedPorts.Reserve();
		using TcpClient client = new();

		// Act
		SocketException refused = await Assert.ThrowsAsync<SocketException>(async () => await client.ConnectAsync(IPAddress.Loopback, port, Ct));

		// Assert
		Assert.Equal(SocketError.ConnectionRefused, refused.SocketErrorCode);
		Assert.False(client.Connected);
	}

	/// <summary>
	/// Verifies that every call returns a port of its own: ports that the helper handed out stay held, so a later call is never given an earlier one.
	/// </summary>
	[Fact]
	public void Reserve_CalledManyTimes_ReturnsDistinctPorts()
	{
		// Arrange
		const int CALLS = 64;

		// Act
		int[] ports = [.. Enumerable.Range(0, CALLS).Select(static _ => ClosedPorts.Reserve())];

		// Assert
		Assert.Equal(CALLS, ports.Distinct().Count());
	}

	/// <summary>
	/// Verifies that a bind to port zero (what every scripted server and every other test listener does to get a port) is never given a returned port: two hundred binds against a hundred held ports. The operating system hands a
	/// port that was just released out again, so a helper that releases its port fails this check as well (measured: it failed in every run).
	/// </summary>
	[Fact]
	public void Reserve_WhenOtherListenersBindPortZero_NoneIsGivenAReservedPort()
	{
		// Arrange
		HashSet<int> reserved = [.. Enumerable.Range(0, 100).Select(static _ => ClosedPorts.Reserve())];

		// Act
		List<int> collisions = [];
		for (int bind = 0; bind < 200; bind++)
		{
			using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
			socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
			int port = ((IPEndPoint)socket.LocalEndPoint!).Port;
			if (reserved.Contains(port))
			{
				collisions.Add(port);
			}
		}

		// Assert
		Assert.Empty(collisions);
	}
}
