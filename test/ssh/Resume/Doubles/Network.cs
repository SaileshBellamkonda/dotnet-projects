// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume.Doubles;

/// <summary>A network in memory the test can cut, which records every byte that crosses it.</summary>
internal sealed class Network : ISshCarrierConnector
{
	private readonly ConcurrentQueue<InMemoryCarrier> _clients = new();
	private readonly ConcurrentQueue<TappedCarrier> _taps = new();

	/// <summary>Gets or sets the server new connections reach.</summary>
	public ResumeServer? Server { get; set; }

	/// <summary>Gets every byte either side received, one array for each carrier.</summary>
	public IReadOnlyList<byte[]> Seen => [.. _taps.Select(static tap => tap.CopySeen())];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the client the other.")]
	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(
			clientEndPoint: new IPEndPoint(IPAddress.Parse("192.0.2.7"), 50000),
			serverEndPoint: new IPEndPoint(IPAddress.Loopback, 22));
		_clients.Enqueue(client);
		TappedCarrier atClient = new(client);
		TappedCarrier atServer = new(server);
		_taps.Enqueue(atClient);
		_taps.Enqueue(atServer);
		Server!.Serve(atServer);

		return ValueTask.FromResult<ISshCarrier>(atClient);
	}

	/// <summary>Cuts every connection, as a lost network does.</summary>
	public void Cut()
	{
		foreach (InMemoryCarrier client in _clients)
		{
			client.Abort();
		}
	}

	/// <summary>Cuts only the connection made last.</summary>
	public void CutLast() => _clients.Last().Abort();

	/// <summary>Cuts the connection that was made as number <paramref name="index"/>.</summary>
	public void Cut(int index) => _clients.ElementAt(index).Abort();
}
