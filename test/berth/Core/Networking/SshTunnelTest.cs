#nullable enable

using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Builders;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Networking;
using GoldBull.Berth.Testing;

using Xunit;

namespace GoldBull.Berth.Tests.Networking;

/// <summary>
/// Runs the SSH server of a stand-in and opens a tunnel to it, as the route from <c>wsl</c> to <c>wslc</c> does.
/// </summary>
public sealed class SshTunnelTest
{
	private const ushort ServerPort = 2222;

	private const ushort ForwardedPort = 8080;

	private const string Password = "tunnel-test";

	private const string Greeting = "hello from the test";

	/// <summary>
	/// A call from inside the container arrives at the test, and the tunnel is disposed while the server runs.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task ATunnelForwardsAndIsDisposedWhileItsServerRuns() => ForwardAndDisposeAsync(removeServerFirst: false);

	/// <summary>
	/// The container can end before the tunnel does, on its own or because it was removed.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public Task ATunnelIsDisposedAfterItsServerIsGone() => ForwardAndDisposeAsync(removeServerFirst: true);

	private static async Task ForwardAndDisposeAsync(bool removeServerFirst)
	{
		CancellationToken token = TestContext.Current.CancellationToken;

		TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		ushort target = (ushort)((IPEndPoint)listener.LocalEndpoint).Port;

		IContainer server = new ContainerBuilder(StandInCommands.SshImage)
			.WithEntrypoint("/bin/sh", "-c")
			.WithCommand(StandInCommands.SshServer(ServerPort))
			.WithEnvironment("PASSWORD", Password)
			.WithPortBinding(ServerPort, true)
			.Build();

		SshTunnel? tunnel = null;

		try
		{
			await server.StartAsync(token).ConfigureAwait(true);

			tunnel = await SshTunnel.OpenAsync(server.GetMappedPublicPort(ServerPort), Password, [(ForwardedPort, target)], token).ConfigureAwait(true);

			Task answering = AnswerAsync(listener, token);

			ExecResult result = await server.ExecAsync(["wget", "-q", "-O", "-", "-T", "20", string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{ForwardedPort}/")], token).ConfigureAwait(true);

			Assert.Equal(Greeting, result.Stdout);
			await answering.ConfigureAwait(true);

			if (removeServerFirst)
			{
				await server.DisposeAsync().ConfigureAwait(true);
			}

			Exception? failure = await Record.ExceptionAsync(() => tunnel.DisposeAsync().AsTask()).ConfigureAwait(true);

			Assert.Null(failure);
		}
		finally
		{
			// A second disposal is harmless, and the first one may not have been reached.
			if (tunnel is not null)
			{
				_ = await Record.ExceptionAsync(() => tunnel.DisposeAsync().AsTask()).ConfigureAwait(true);
			}

			await server.DisposeAsync().ConfigureAwait(true);
			listener.Dispose();
		}
	}

	private static async Task AnswerAsync(TcpListener listener, CancellationToken cancellationToken)
	{
		using TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
		NetworkStream stream = client.GetStream();

		// The request fits one read.
		_ = await stream.ReadAsync(new byte[4096], cancellationToken).ConfigureAwait(false);

		byte[] response = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"HTTP/1.1 200 OK\r\nContent-Length: {Greeting.Length}\r\nConnection: close\r\n\r\n{Greeting}"));
		await stream.WriteAsync(response, cancellationToken).ConfigureAwait(false);
	}
}
