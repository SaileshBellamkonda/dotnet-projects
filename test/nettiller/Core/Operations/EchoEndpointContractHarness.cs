// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // the harness runs over the experimental channel contract

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The line echo endpoint over in-memory channels: the connection that carries it is a session protocol without a shell whose channel provider is an <see cref="InMemoryChannelProvider"/>, and the server end of each channel is served here.
/// </summary>
internal sealed class EchoEndpointContractHarness : LineEndpointContractHarness
{
	private readonly Server _server;

	private EchoEndpointContractHarness(LineEchoDevice device, Server server)
		: base(
			device,
			new DeviceEndpointDescriptor { Key = "echo", DefaultPort = 7, Carrier = EndpointCarrier.Channel, CarrierService = "echo", AcceptedSecrets = TransportSecretKinds.Password },
			LineChannelEndpoint.Over(DeviceChannelRequest.ForService("echo")),
			new DeviceCredentials("netops", "echo-fake"),
			new DeviceCredentials("netops", "other-echo-fake"),
			server.Register,
			static (services, sink) => services.AddLogging(logging => logging.AddProvider(sink).SetMinimumLevel(LogLevel.Trace)))
	{
		_server = server;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the server and disposes it.")]
	internal static EchoEndpointContractHarness Create(bool supportsStreams = false)
	{
		LineEchoDevice device = new();
		return new EchoEndpointContractHarness(device, new Server(device)) { Capabilities = new() { SupportsStreams = supportsStreams } };
	}

	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync().ConfigureAwait(false);
		await _server.DisposeAsync().ConfigureAwait(false);
	}

	private sealed class Server : IAsyncDisposable
	{
		private readonly Lock _gate = new();

		private readonly List<(InMemoryChannelPair Pair, Task Serving)> _channels = [];

		private readonly LineEchoDevice _device;

		private readonly InMemoryChannelProvider _provider;

		internal Server(LineEchoDevice device)
		{
			_device = device;
			_provider = new InMemoryChannelProvider(Accept);
		}

		internal void Register(INetTillerBuilder builder)
		{
			_ = builder.Services.AddSingleton(_provider);
			_ = builder
				.UseCustomProtocol("Tests", TransportDescriptor.ForSshLike(), new CarrierTransportFactory(new LoopbackEchoEndpoint()))
				.ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<IDeviceChannelProvider, CarrierChannels>());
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

		private void Accept(DeviceChannelRequest request, InMemoryChannelPair pair)
		{
			_device.Connected();
			lock (_gate)
			{
				_channels.Add((pair, Task.Run(() => ServeAsync(pair.ServerStream))));
			}
		}

		private async Task ServeAsync(Stream stream)
		{
			try
			{
				using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
				while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
				{
					await stream.WriteAsync(Encoding.UTF8.GetBytes(_device.Answer(line) + "\n")).ConfigureAwait(false);
				}
			}
			catch (Exception ex) when (ex is IOException or ObjectDisposedException or DeviceConnectionException)
			{
				// The client closed the channel while the server was at work.
				_ = ex;
			}
		}
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container activates it.")]
	private sealed class CarrierChannels(InMemoryChannelProvider channels) : IDeviceCapabilityProvider<IDeviceChannelProvider>
	{
		public ValueTask<IDeviceChannelProvider?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IDeviceChannelProvider?>(context.DeviceTransport is CarrierTransport ? channels : null);
	}
}
