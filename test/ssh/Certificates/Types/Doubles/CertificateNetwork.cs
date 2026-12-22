// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>Connections in memory from the address the test chooses, with the bytes of both sides recorded.</summary>
internal sealed class CertificateNetwork : ISshCarrierConnector, ISshServerListener, ISshServerListenerFactory
{
	private readonly Channel<ISshCarrier> _queue = System.Threading.Channels.Channel.CreateUnbounded<ISshCarrier>();
	private readonly ConcurrentQueue<TappedCarrier> _servers = new();

	public IPAddress ClientAddress { get; set; } = IPAddress.Parse("192.0.2.9");

	public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

	/// <summary>Gets what the server of the last connection received.</summary>
	public byte[] ReceivedByServer => _servers.Last().CopySeen();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(ClientAddress, 50000),
			serverEndPoint: LocalEndPoint);
		TappedCarrier atClient = new(client);
		TappedCarrier atServer = new(server);
		_servers.Enqueue(atServer);
		_queue.Writer.TryWrite(atServer);

		return ValueTask.FromResult<ISshCarrier>(atClient);
	}

	public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

	public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			return await _queue.Reader.ReadAsync(cancellationToken);
		}
		catch (ChannelClosedException)
		{
			throw new ObjectDisposedException(nameof(CertificateNetwork));
		}
	}

	public ValueTask DisposeAsync()
	{
		_queue.Writer.TryComplete();

		return ValueTask.CompletedTask;
	}
}
