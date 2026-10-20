// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.DTFx.Activities.Mail;

/// <summary>
/// The closed port of the fake SMTP server: the tests that send mail to a port nothing listens on need that port to stay closed while the other tests of the process start listeners of their own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FakeSmtpServerClosedPortTests
{
	/// <summary>
	/// Verifies that a listener started the way the fake server starts (a default listener on the loopback interface) cannot take the reserved port. A port that was only bound and released is free again at once.
	/// </summary>
	[Fact]
	public void ReserveClosedPort_WhenAListenerStartsOnThePortAfterwards_TheStartFails()
	{
		// Arrange
		int port = FakeSmtpServer.ReserveClosedPort();

		// Act
		SocketException failure = Assert.Throws<SocketException>(() =>
		{
			using TcpListener listener = new(IPAddress.Loopback, port);
			listener.Start();
		});

		// Assert
		Assert.Equal(SocketError.AddressAlreadyInUse, failure.SocketErrorCode);
	}

	/// <summary>
	/// Verifies that a connection to the reserved port is refused at once, so that a send fails with a connection error and not after a timeout.
	/// </summary>
	[Fact]
	public async Task ReserveClosedPort_WhenAClientConnects_TheConnectionIsRefused()
	{
		// Arrange
		int port = FakeSmtpServer.ReserveClosedPort();
		using TcpClient client = new();

		// Act
		SocketException refused = await Assert.ThrowsAsync<SocketException>(async () => await client.ConnectAsync(IPAddress.Loopback, port, TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(SocketError.ConnectionRefused, refused.SocketErrorCode);
	}
}
