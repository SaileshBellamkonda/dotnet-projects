// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003, GBNP0005 // the harness drives the experimental operation runner over the experimental channel doubles

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The line echo endpoint with a connection of its own over an in-memory channel, for the test project of a package that adds guards, policies or gates: it needs no transport, so it brings no reference beyond the ones of this
/// library. A package's tests derive it and supply the runner or policy of their package.
/// </summary>
internal abstract class MemoryLineEndpointContractHarness : LineEndpointContractHarness
{
	private readonly Server _server;

	protected MemoryLineEndpointContractHarness()
		: this(new LineEchoDevice())
	{
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the server and disposes it.")]
	private MemoryLineEndpointContractHarness(LineEchoDevice device)
		: this(device, new Server(device))
	{
	}

	private MemoryLineEndpointContractHarness(LineEchoDevice device, Server server)
		: base(
			device,
			new DeviceEndpointDescriptor { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Password },
			server.ConnectAsync,
			new DeviceCredentials("netops", "echo-fake"),
			new DeviceCredentials("netops", "other-echo-fake"),
			static _ => { },
			static (services, sink) => _ = services.AddSingleton<ILoggerFactory>(new SinkLoggerFactory(sink)).AddSingleton(typeof(ILogger<>), typeof(Logger<>))) =>
		_server = server;

	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync().ConfigureAwait(false);
		await _server.DisposeAsync().ConfigureAwait(false);
	}

	// The logging package is no reference of this library, so the recording provider is put behind a factory of its own. A logger of the provider takes every level.
	private sealed class SinkLoggerFactory(ILoggerProvider sink) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => sink.CreateLogger(categoryName);

		public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

		public void Dispose()
		{
		}
	}

	private sealed class Server(LineEchoDevice device) : IAsyncDisposable
	{
		private readonly Lock _gate = new();

		private readonly List<(InMemoryChannelPair Pair, Task Serving)> _channels = [];

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns the pair and disposes it.")]
		internal ValueTask<DeviceEndpointConnection> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();
			InMemoryChannelPair pair = new();
			device.Connected();
			lock (_gate)
			{
				_channels.Add((pair, Task.Run(() => ServeAsync(pair.ServerStream), CancellationToken.None)));
			}

			return ValueTask.FromResult(new DeviceEndpointConnection(new LineChannelConnection(pair.Channel), new DeviceEndpointInfo { ServerIdentity = "line-echo" }));
		}

		public async ValueTask DisposeAsync()
		{
			(InMemoryChannelPair Pair, Task Serving)[] channels;
			lock (_gate)
			{
				channels = [.. _channels];
			}

			foreach ((InMemoryChannelPair pair, Task serving) in channels)
			{
				await pair.DisposeAsync().ConfigureAwait(false);
				await serving.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
			}
		}

		private async Task ServeAsync(Stream stream)
		{
			try
			{
				using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
				while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
				{
					await stream.WriteAsync(Encoding.UTF8.GetBytes(device.Answer(line) + "\n")).ConfigureAwait(false);
				}
			}
			catch (Exception ex) when (ex is IOException or ObjectDisposedException or DeviceConnectionException)
			{
				// The client closed the channel while the server was at work.
				_ = ex;
			}
		}
	}
}
