// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A shell connection to an in-process server through a relay that the test can hold or cut.
/// </summary>
internal sealed class RelayedConnection : IAsyncDisposable
{
	private RelayedConnection(CarrierServer server, CountingRelay relay, SshShellTransport transport)
	{
		Server = server;
		Relay = relay;
		Transport = transport;
	}

	internal CarrierServer Server { get; }

	internal CountingRelay Relay { get; }

	internal SshShellTransport Transport { get; }

	internal static async Task<RelayedConnection> OpenAsync(CarrierServerOptions options, CancellationToken cancellationToken, TimeProvider? time = null)
	{
		CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: cancellationToken);
		CountingRelay relay = new(server.Port);
		IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(CarrierServer.HOST, relay.Port, server.FingerprintSha256))
			.CreateAsync(SshHarness.Request(CarrierServer.HOST, relay.Port, closeTimeout: TimeSpan.FromSeconds(2), time: time), cancellationToken);
		return new RelayedConnection(server, relay, (SshShellTransport)transport);
	}

	internal static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(10));
		while (!condition())
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), deadline.Token);
		}
	}

	public async ValueTask DisposeAsync()
	{
		Relay.Resume();
		await Transport.DisposeAsync();
		Relay.Dispose();
		await Server.DisposeAsync();
	}
}
