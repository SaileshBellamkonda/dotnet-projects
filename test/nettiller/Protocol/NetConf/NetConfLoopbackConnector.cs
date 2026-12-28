// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Opens one in-memory channel pair for each connect, with the loopback server on its far end.</summary>
internal sealed class NetConfLoopbackConnector : INetConfConnector, IAsyncDisposable
{
	private readonly Lock _gate = new();

	private readonly List<InMemoryChannelPair> _pairs = [];

	private readonly List<Task> _serving = [];

	internal NetConfLoopbackConnector(params string[] capabilities) => Server = new(Clock, capabilities);

	internal ManualTimeProvider Clock { get; } = new();

	internal NetConfLoopbackServer Server { get; }

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector keeps each pair and disposes it.")]
	public ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		InMemoryChannelPair pair = new(DeviceChannelKind.Service, faults: Server.ChannelFaults);
		lock (_gate)
		{
			_pairs.Add(pair);

			// The session outlives the connect and its token.
			_serving.Add(Server.ServeAsync(pair.ServerStream, CancellationToken.None));
		}

		return ValueTask.FromResult(pair.Channel.Stream);
	}

	// The server answers close-session before it ends the session, so a client can be done while the end is still to come.
	internal async Task SessionsEndedAsync(CancellationToken cancellationToken)
	{
		Task[] serving;
		lock (_gate)
		{
			serving = [.. _serving];
		}

		await Task.WhenAll(serving).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		InMemoryChannelPair[] pairs;
		Task[] serving;
		lock (_gate)
		{
			pairs = [.. _pairs];
			serving = [.. _serving];
		}

		foreach (InMemoryChannelPair pair in pairs)
		{
			await pair.DisposeAsync().ConfigureAwait(false);
		}

		await Task.WhenAll(serving).ConfigureAwait(false);
	}
}
