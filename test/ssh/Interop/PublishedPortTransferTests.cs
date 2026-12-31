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
	[InlineData(1, false)]
	[InlineData(8, false)]
	[InlineData(1, true)]
	[InlineData(8, true)]
	public async Task PublishedPort_EchoesWhatIsSent(int connections, bool atTheAddressOfWsl)
	{
		Assert.SkipUnless(!atTheAddressOfWsl || OperatingSystem.IsWindows(), "Only Windows reaches a published port through WSL.");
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

		// The name of the host goes through the relay of WSL to the loopback of Windows; the address of its machine does not.
		string host = atTheAddressOfWsl ? await AddressOfWslAsync(cancellationToken) : container.Hostname;
		int port = container.GetMappedPublicPort(ECHO_PORT);

		string[] results = await Task.WhenAll(Enumerable.Range(0, connections).Select(_ => EchoAsync(host, port, cancellationToken)));

		Assert.All(results, static result => Assert.Equal("all", result));
	}

	// The IPv4 address of the machine of WSL, which every distribution of it shares.
	private static async Task<string> AddressOfWslAsync(CancellationToken cancellationToken)
	{
		string[] distributions = (await WslAsync(cancellationToken, "--list", "--quiet")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		string distribution = distributions.First(static name => name.StartsWith("berth-", StringComparison.Ordinal));
		string route = await WslAsync(cancellationToken, "--distribution", distribution, "--user", "root", "--exec", "/bin/sh", "-c", "ip -4 route get 1.1.1.1");

		// 1.1.1.1 via 172.20.0.1 dev eth0  src 172.20.1.2
		string[] words = route.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		int source = Array.IndexOf(words, "src");
		Assert.True(source >= 0 && source + 1 < words.Length, $"The distribution {distribution} of WSL has no address: {route}");

		return words[source + 1];
	}

	private static async Task<string> WslAsync(CancellationToken cancellationToken, params string[] arguments)
	{
		ProcessStartInfo start = new("wsl.exe", arguments) { RedirectStandardOutput = true };
		start.Environment["WSL_UTF8"] = "1";
		using Process process = Process.Start(start)!;
		string output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
		await process.WaitForExitAsync(cancellationToken);

		return output;
	}

	// Sends and receives at once, as an SSH channel does, and says how far it came when it does not finish.
	private static async Task<string> EchoAsync(string host, int port, CancellationToken cancellationToken)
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
			await client.ConnectAsync(host, port, deadline.Token);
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
