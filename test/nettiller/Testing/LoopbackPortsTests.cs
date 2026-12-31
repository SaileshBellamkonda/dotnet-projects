// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The closed loopback ports of the public test kit: a test that connects to one expects a refusal, so nothing may answer on it for as long as the process runs.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LoopbackPortsTests
{
	/// <summary>Verifies that a connection to the reserved port is refused at once, so that a client reports a connect failure and not a timeout.</summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ReserveClosed_ConnectingToThePort_IsRefused()
	{
		// Arrange
		int port = LoopbackPorts.ReserveClosed();
		using TcpClient client = new();

		// Act
		SocketException failure = await Assert.ThrowsAsync<SocketException>(async () => await client.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(SocketError.ConnectionRefused, failure.SocketErrorCode);
	}

	/// <summary>Verifies that a server which binds the reserved port afterwards, the way the scripted servers bind, cannot.</summary>
	[Fact]
	public void ReserveClosed_WhenAServerBindsThePortAfterwards_TheBindFails()
	{
		// Arrange
		int port = LoopbackPorts.ReserveClosed();

		// Act
		SocketException failure = Assert.Throws<SocketException>(() =>
		{
			using TcpListener listener = new(IPAddress.Loopback, port);
			listener.Start();
		});

		// Assert
		// Windows may answer a bind of an exclusively held port with "access denied".
		Assert.Contains(failure.SocketErrorCode, (SocketError[])[SocketError.AddressAlreadyInUse, SocketError.AccessDenied]);
	}
}
