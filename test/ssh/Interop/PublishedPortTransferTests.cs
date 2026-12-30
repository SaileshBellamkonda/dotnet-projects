// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Interop;

/// <summary>
/// Bytes go to a published port of a container and come back, over plain TCP and with no SSH on the way. The large SSH
/// transfers of this assembly use the same path, so a stall here is one of the network, and a pass points at SSH.
/// </summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PublishedPortTransferTests
{
	private const string IMAGE = "alpine:3.20.0";

	private const ushort ECHO_PORT = 5001;

	private const int LENGTH = 4 * 1024 * 1024;

	[Theory]
	[InlineData(1)]
	[InlineData(8)]
	public async Task PublishedPort_EchoesWhatIsSent(int connections)
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine is reachable.");
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IContainer container = new ContainerBuilder(IMAGE)
			.WithCommand("nc", "-lk", "-p", "5001", "-e", "cat")
			.WithPortBinding(ECHO_PORT, assignRandomHostPort: true)
			.Build();
		await using ConfiguredAsyncDisposable containerScope = container.ConfigureAwait(true);
		await container.StartAsync(cancellationToken);
		// The server listens a moment after its container starts.
		await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);

		string[] results = await Task.WhenAll(Enumerable.Range(0, connections).Select(_ => EchoAsync(container, cancellationToken)));

		Assert.All(results, static result => Assert.Equal("all", result));
	}

	// Sends and receives at once, as an SSH channel does, and says how far it came when it does not finish.
	private static async Task<string> EchoAsync(IContainer container, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(60));
		byte[] data = RandomNumberGenerator.GetBytes(LENGTH);
		byte[] echoed = new byte[LENGTH];
		int sent = 0;
		int received = 0;
		Stopwatch watch = Stopwatch.StartNew();
		try
		{
			using TcpClient client = new();
			await client.ConnectAsync(container.Hostname, container.GetMappedPublicPort(ECHO_PORT), deadline.Token);
			NetworkStream stream = client.GetStream();

			async Task SendAsync()
			{
				for (int offset = 0; offset < LENGTH; offset += 32 * 1024)
				{
					await stream.WriteAsync(data.AsMemory(offset, Math.Min(32 * 1024, LENGTH - offset)), deadline.Token);
					sent = Math.Min(offset + (32 * 1024), LENGTH);
				}
			}

			async Task ReceiveAsync()
			{
				while (received < LENGTH)
				{
					int count = await stream.ReadAsync(echoed.AsMemory(received), deadline.Token);
					if (count == 0)
					{
						break;
					}

					received += count;
				}
			}

			await Task.WhenAll(SendAsync(), ReceiveAsync());

			return received == LENGTH && data.AsSpan().SequenceEqual(echoed) ? "all" : $"sent {sent}, received {received}, or changed";
		}
		catch (Exception exception) when (exception is OperationCanceledException or IOException or SocketException)
		{
			return $"sent {sent}, received {received} of {LENGTH} in {watch.Elapsed.TotalSeconds:F1} s: {exception.GetType().Name}";
		}
	}
}
