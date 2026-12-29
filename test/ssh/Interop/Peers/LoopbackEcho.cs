// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Interop.Peers;

/// <summary>A TCP service on the loopback address of this machine that sends back what it receives: a target for forwarding.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class LoopbackEcho : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Task _accepting;

	public LoopbackEcho()
	{
		_listener.Start();
		_accepting = AcceptAsync();
	}

	/// <summary>Gets the port it listens on.</summary>
	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync();
		await _accepting;
		_listener.Dispose();
		_stop.Dispose();
	}

	private async Task EchoAsync(TcpClient client)
	{
		using (client)
		{
			try
			{
				NetworkStream stream = client.GetStream();
				await stream.CopyToAsync(stream, _stop.Token);
			}
			catch (Exception exception) when (exception is IOException or OperationCanceledException)
			{
				// The other end closed, or the service is stopping. The end that reads sees what is missing.
			}
		}
	}

	private async Task AcceptAsync()
	{
		try
		{
			while (true)
			{
				_ = EchoAsync(await _listener.AcceptTcpClientAsync(_stop.Token));
			}
		}
		catch (OperationCanceledException)
		{
			// The service is stopping.
		}
	}
}
