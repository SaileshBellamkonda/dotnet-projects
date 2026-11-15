// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The dispose of the Telnet transport when a second caller arrives while the first one is still closing the socket.
/// </summary>
public sealed class TelnetTransportDisposeTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task SecondDispose_WhileTheFirstIsReleasingTheSocket_WaitsForTheCloseToFinish()
	{
		// Arrange
		await using LoopbackDevice device = new();
		using HookedTcpClient client = new();
		await client.ConnectAsync(IPAddress.Loopback, device.Port, Ct);
		_ = await device.AcceptAsync(Ct);
		TelnetTransport transport = TelnetTransport.Start(client, TelnetHarness.Request(device.Port));
		Task? second = null;
		bool secondCompletedAtOnce = false;
		client.OnDispose = () =>
		{
			// The hook runs inside the first dispose, while the socket is being released: a second caller arrives at that moment. The result is only captured here, because the release swallows
			// an exception thrown by the hook.
			second = transport.DisposeAsync().AsTask();
			secondCompletedAtOnce = second.IsCompleted;
		};

		// Act
		await transport.DisposeAsync();
		Assert.NotNull(second);
		await second;

		// Assert
		Assert.False(secondCompletedAtOnce);
		Assert.True(transport.ReceiveLoop.IsCompleted);
	}

	[Fact]
	public async Task Dispose_CalledAgain_ReturnsTheTaskOfTheFirstClose()
	{
		// Arrange
		await using LoopbackDevice device = new();
		using TcpClient client = new();
		await client.ConnectAsync(IPAddress.Loopback, device.Port, Ct);
		_ = await device.AcceptAsync(Ct);
		TelnetTransport transport = TelnetTransport.Start(client, TelnetHarness.Request(device.Port));

		// Act
		Task first = transport.DisposeAsync().AsTask();
		await first;
		Task again = transport.DisposeAsync().AsTask();

		// Assert
		Assert.Same(first, again);
	}

	/// <summary>A client that tells the test when its socket is being disposed.</summary>
	private sealed class HookedTcpClient : TcpClient
	{
		private int _hooked;

		/// <summary>Gets or sets the action that runs once, when the client is disposed.</summary>
		/// <value>The action, or <see langword="null"/> for none.</value>
		internal Action? OnDispose { get; set; }

		/// <inheritdoc/>
		protected override void Dispose(bool disposing)
		{
			if (disposing && Interlocked.Exchange(ref _hooked, 1) == 0)
			{
				OnDispose?.Invoke();
			}

			base.Dispose(disposing);
		}
	}
}
