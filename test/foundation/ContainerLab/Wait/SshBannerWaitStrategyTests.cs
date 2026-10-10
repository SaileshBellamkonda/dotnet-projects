// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.ContainerLab.Wait;

/// <summary>
/// Docker-free unit tests of <see cref="SshBannerWaitStrategy"/>: a real local <see cref="TcpListener"/> plays the role of the containerlab node, no Docker and
/// no containerlab involved.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshBannerWaitStrategyTests
{
	/// <summary>Verifies that a real SSH identification line is recognized as ready.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsTrue_WhenTheListenerSendsARealSshBanner()
	{
		// Arrange
		await using FakeNode node = await FakeNode.StartAsync(TestContext.Current.CancellationToken);
		Task serverTask = node.AcceptAndSendAsync("SSH-2.0-OpenSSH_10.3\r\n"u8.ToArray(), TestContext.Current.CancellationToken);

		SshBannerWaitStrategy strategy = new();

		// Act
		bool ready = await strategy.IsReadyAsync(node.Endpoint, TestContext.Current.CancellationToken);
		await serverTask;

		// Assert
		Assert.True(ready);
	}

	/// <summary>Verifies that a connection reset by the peer while the banner is being read is reported as not ready, rather than throwing.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsFalse_WhenThePeerResetsTheConnectionWhileReading()
	{
		// Arrange
		await using FakeNode node = await FakeNode.StartAsync(TestContext.Current.CancellationToken);
		Task serverTask = node.AcceptAndResetAsync(TestContext.Current.CancellationToken);

		SshBannerWaitStrategy strategy = new();

		// Act
		bool ready = await strategy.IsReadyAsync(node.Endpoint, TestContext.Current.CancellationToken);
		await serverTask;

		// Assert
		Assert.False(ready);
	}

	/// <summary>Verifies that text lines before the identification line, which RFC 4253 section 4.2 allows, do not stop the banner from being recognized.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsTrue_WhenTextLinesPrecedeTheSshBanner()
	{
		// Arrange
		await using FakeNode node = await FakeNode.StartAsync(TestContext.Current.CancellationToken);
		Task serverTask = node.AcceptAndSendAsync("welcome text\r\nauthorized use only\r\nSSH-2.0-test\r\n"u8.ToArray(), TestContext.Current.CancellationToken);

		SshBannerWaitStrategy strategy = new();

		// Act
		bool ready = await strategy.IsReadyAsync(node.Endpoint, TestContext.Current.CancellationToken);
		await serverTask;

		// Assert
		Assert.True(ready);
	}

	/// <summary>Verifies that endless text lines without an identification line are not read forever.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsFalse_WhenTooManyTextLinesPrecedeTheBanner()
	{
		// Arrange
		await using FakeNode node = await FakeNode.StartAsync(TestContext.Current.CancellationToken);
		byte[] noise = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("noise\r\n", 100)) + "SSH-2.0-test\r\n");
		Task serverTask = node.AcceptAndSendAsync(noise, TestContext.Current.CancellationToken);

		SshBannerWaitStrategy strategy = new();

		// Act
		bool ready = await strategy.IsReadyAsync(node.Endpoint, TestContext.Current.CancellationToken);
		await serverTask;

		// Assert
		Assert.False(ready);
	}

	/// <summary>Verifies that a line not starting with the SSH identification prefix is not recognized as ready.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsFalse_WhenTheListenerSendsANonSshLine()
	{
		// Arrange
		await using FakeNode node = await FakeNode.StartAsync(TestContext.Current.CancellationToken);
		Task serverTask = node.AcceptAndSendAsync("HTTP/1.1 400 Bad Request\r\n"u8.ToArray(), TestContext.Current.CancellationToken);

		SshBannerWaitStrategy strategy = new();

		// Act
		bool ready = await strategy.IsReadyAsync(node.Endpoint, TestContext.Current.CancellationToken);
		await serverTask;

		// Assert
		Assert.False(ready);
	}

	/// <summary>Verifies that a connection accepted but never sent a banner times out as not-ready instead of hanging forever.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsFalse_WhenTheConnectionIsAcceptedButNoBannerArrives()
	{
		// Arrange
		await using FakeNode node = await FakeNode.StartAsync(TestContext.Current.CancellationToken);
		using CancellationTokenSource holdOpenCts = new();
		Task serverTask = node.AcceptAndHoldOpenAsync(holdOpenCts.Token);

		SshBannerWaitStrategy strategy = new(TimeSpan.FromMilliseconds(250));

		// Act
		bool ready = await strategy.IsReadyAsync(node.Endpoint, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(ready);
		await holdOpenCts.CancelAsync();
		await serverTask;
	}

	/// <summary>Verifies that a connection refused (nothing listening) is reported as not ready, rather than throwing.</summary>
	[Fact]
	public async Task IsReadyAsync_ReturnsFalse_WhenNothingIsListeningOnThePort()
	{
		// Arrange
		int freePort = ClosedPorts.Reserve();
		SshBannerWaitStrategy strategy = new();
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
		SshBannerWaitStrategy strategy = new();

		// Act
		Task Act() => strategy.IsReadyAsync(null!, TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAsync<ArgumentNullException>(Act);
	}

	/// <summary>Verifies that a new instance defaults its read timeout to 5 seconds.</summary>
	[Fact]
	public void New_DefaultsReadTimeoutToFiveSeconds()
	{
		// Arrange / Act
		SshBannerWaitStrategy strategy = new();

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(5), strategy.ReadTimeout);
	}

	/// <summary>Verifies that a non-positive explicit read timeout is rejected.</summary>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_ThrowsArgumentOutOfRangeException_WhenReadTimeoutIsNotPositive(int milliseconds)
	{
		// Arrange
		TimeSpan readTimeout = TimeSpan.FromMilliseconds(milliseconds);

		// Act
		SshBannerWaitStrategy Act() => new(readTimeout);

		// Assert
		Assert.Throws<ArgumentOutOfRangeException>(Act);
	}

	// A trivial, real TCP server standing in for a containerlab node's published SSH port, scoped to a single test.
	private sealed class FakeNode : IAsyncDisposable
	{
		private readonly TcpListener _listener;

		private FakeNode(TcpListener listener, ContainerLabNodeEndpoint endpoint)
		{
			_listener = listener;
			Endpoint = endpoint;
		}

		public ContainerLabNodeEndpoint Endpoint { get; }

		public static Task<FakeNode> StartAsync(CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();
			TcpListener listener = new(IPAddress.Loopback, 0);
			listener.Start();
			int port = ((IPEndPoint)listener.LocalEndpoint).Port;
			return Task.FromResult(new FakeNode(listener, new ContainerLabNodeEndpoint { Host = "127.0.0.1", Port = port }));
		}

		public async Task AcceptAndSendAsync(byte[] banner, CancellationToken cancellationToken)
		{
			using TcpClient serverClient = await _listener.AcceptTcpClientAsync(cancellationToken);
			await using NetworkStream stream = serverClient.GetStream();
			await stream.WriteAsync(banner, cancellationToken);
		}

		public async Task AcceptAndResetAsync(CancellationToken cancellationToken)
		{
			Socket serverSocket = await _listener.AcceptSocketAsync(cancellationToken);

			// A zero linger time makes the close send a reset instead of an orderly shutdown.
			serverSocket.LingerState = new LingerOption(true, 0);
			serverSocket.Close(0);
		}

		public async Task AcceptAndHoldOpenAsync(CancellationToken holdOpenToken)
		{
			using TcpClient serverClient = await _listener.AcceptTcpClientAsync(CancellationToken.None);
			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, holdOpenToken);
			}
			catch (OperationCanceledException)
			{
				// Expected: the test cancels this token once it no longer needs the connection held open.
			}
		}

		public ValueTask DisposeAsync()
		{
			_listener.Stop();
			return ValueTask.CompletedTask;
		}
	}
}
