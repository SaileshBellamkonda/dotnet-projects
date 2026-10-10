// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Docker-free unit tests of <see cref="TcpPortOpenWaitStrategy"/>: real sockets on loopback, no Docker and no containerlab involved.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TcpPortOpenWaitStrategyTests
{
	/// <summary>Verifies that a connection accepted by a real listener is reported as ready.</summary>
	/// <remarks>
	/// No application-level <c>AcceptTcpClientAsync</c> call is needed for this assertion: the OS-level listen backlog completes the TCP handshake as soon as
	/// <see cref="TcpListener.Start()"/> has been called, which is exactly the real-world condition <see cref="TcpPortOpenWaitStrategy"/>'s own documented
	/// weaker-signal caveat is about.
	/// </remarks>
	[Fact]
	public async Task IsReadyAsync_ReturnsTrue_WhenAListenerAcceptsTheConnection()
	{
		// Arrange
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;

		TcpPortOpenWaitStrategy strategy = new();
		ContainerLabNodeEndpoint endpoint = new() { Host = "127.0.0.1", Port = port };

		// Act
		bool ready = await strategy.IsReadyAsync(endpoint, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(ready);
		listener.Stop();
	}

	/// <summary>Verifies that a port nothing is listening on is reported as not ready, rather than throwing.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsFalse_WhenNothingIsListeningOnThePort()
	{
		// Arrange
		int freePort = ClosedPorts.Reserve();
		TcpPortOpenWaitStrategy strategy = new();
		ContainerLabNodeEndpoint endpoint = new() { Host = "127.0.0.1", Port = freePort };

		// Act
		bool ready = await strategy.IsReadyAsync(endpoint, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(ready);
	}

	/// <summary>Verifies that a <see langword="null"/> endpoint is rejected before any socket is opened.</summary>
	[Fact]
	public async Task IsReadyAsync_ThrowsArgumentNullException_WhenEndpointIsNull()
	{
		// Arrange
		TcpPortOpenWaitStrategy strategy = new();

		// Act
		Task Act() => strategy.IsReadyAsync(null!, TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentNullException>(Act);
	}
}
