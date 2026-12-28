#nullable enable

using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Networking;

namespace GoldBull.Berth.Tests.Networking;

public sealed class TcpRelayTest
{
	[Fact]
	public async Task BytesPassBothWaysAndTheEndOfASenderIsPassedOn()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using TcpListener server = new(IPAddress.Loopback, 0);
		server.Start();
		await using TcpRelay relay = TcpRelay.Start(IPAddress.Loopback, 0, 1, (IPEndPoint)server.LocalEndpoint);
		using TcpClient client = new();
		await client.ConnectAsync(IPAddress.Loopback, relay.Port, cancellationToken);
		using TcpClient accepted = await server.AcceptTcpClientAsync(cancellationToken);

		// A TcpClient hands out no stream once its socket was shut down.
		NetworkStream stream = client.GetStream();

		await stream.WriteAsync(Encoding.ASCII.GetBytes("request"), cancellationToken);
		client.Client.Shutdown(SocketShutdown.Send);

		Assert.Equal("request", await ReadToEndAsync(accepted.GetStream(), cancellationToken));

		await accepted.GetStream().WriteAsync(Encoding.ASCII.GetBytes("response"), cancellationToken);
		accepted.Close();

		Assert.Equal("response", await ReadToEndAsync(stream, cancellationToken));
	}

	[Theory]
	[InlineData("0.0.0.0")]
	[InlineData("::")]
	public void ARelayDoesNotListenOnEveryInterface(string address)
		=> Assert.Throws<ArgumentException>(() => TcpRelay.Start(IPAddress.Parse(address), 0, 1, new IPEndPoint(IPAddress.Loopback, 80)));

	private static async Task<string> ReadToEndAsync(NetworkStream stream, CancellationToken cancellationToken)
	{
		using StreamReader reader = new(stream, Encoding.ASCII, leaveOpen: true);
		return await reader.ReadToEndAsync(cancellationToken)
			.ConfigureAwait(false);
	}
}
