// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using FxSsh;
using FxSsh.Services;

#pragma warning disable GBNP0003, GBNP0005 // the harness drives the experimental operation runner over the experimental channel contract

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The line echo endpoint over exec channels of an SSH connection without a shell, against the in-process SSH server. The endpoint is <see cref="LineChannelEndpoint"/>, which knows nothing of SSH: what is SSH here is the
/// connection that carries it and the server.
/// </summary>
internal sealed class SshExecEndpointContractHarness : LineEndpointContractHarness
{
	private const string COMMAND = "line-echo";

	private const string OTHER_USER = "netops-2";

	private const string OTHER_PASSWORD = "s3cret-Other0";

	private readonly CarrierServer _server;

	private SshExecEndpointContractHarness(LineEchoDevice device, CarrierServer server)
		: base(
			device,
			new DeviceEndpointDescriptor { Key = "echo", DefaultPort = server.Port, Carrier = EndpointCarrier.Channel, CarrierService = "unused-for-exec", AcceptedSecrets = TransportSecretKinds.Password },
			LineChannelEndpoint.Over(DeviceChannelRequest.ForCommand(COMMAND)),
			new DeviceCredentials(CarrierServerOptions.DEFAULT_USER, CarrierServerOptions.DEFAULT_PASSWORD),
			new DeviceCredentials(OTHER_USER, OTHER_PASSWORD),
			builder => _ = builder
				.UseCustomProtocol("Tests", SshTransportFactory.Descriptor, new LoopbackFactory(SshHarness.Factory(SshHarness.Pinned(server))))
				.ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<IDeviceChannelProvider, SshDeviceChannelCapabilityProvider>()),
			static (services, sink) => services.AddLogging(logging => logging.AddProvider(sink).SetMinimumLevel(LogLevel.Trace)))
	{
		_server = server;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the server and disposes it.")]
	internal static SshExecEndpointContractHarness Create()
	{
		LineEchoDevice device = new();
		CarrierServerOptions options = new() { ExecHandler = (channel, command, _) => Serve(device, channel, command) };
		options.Accounts[OTHER_USER] = OTHER_PASSWORD;

		return new SshExecEndpointContractHarness(device, new CarrierServer(options));
	}

	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync().ConfigureAwait(false);
		_server.Dispose();
	}

	// The server side of one exec channel: each line that arrives is answered; the server raises the data of a channel one block at a time.
	private static bool Serve(LineEchoDevice device, SessionChannel channel, string command)
	{
		if (!string.Equals(command, COMMAND, StringComparison.Ordinal))
		{
			return false;
		}

		device.Connected();
		List<byte> pending = [];
		channel.DataReceived += (_, data) =>
		{
			pending.AddRange(data.Span);
			for (int end = pending.IndexOf((byte)'\n'); end >= 0; end = pending.IndexOf((byte)'\n'))
			{
				string line = Encoding.UTF8.GetString([.. pending[..end]]);
				pending.RemoveRange(0, end + 1);
				Send(channel, device.Answer(line) + "\n");
			}
		};
		return true;
	}

	private static void Send(SessionChannel channel, string text)
	{
		try
		{
			channel.SendData(Encoding.UTF8.GetBytes(text));
		}
		catch (Exception ex) when (ex is ObjectDisposedException or IOException or SocketException or InvalidOperationException or SshConnectionException)
		{
			// The client is gone: nothing to tell it.
			_ = ex;
		}
	}

	// A scenario gives every call a device name of its own, which no resolver knows: the connection goes to the in-process server whatever the name is.
	private sealed class LoopbackFactory(IDeviceTransportFactory inner) : IDeviceTransportFactory
	{
		public string Name => inner.Name;

		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default) =>
			inner.CreateAsync(
				new DeviceTransportRequest
				{
					Host = CarrierServer.HOST,
					Port = request.Port,
					DeviceType = request.DeviceType,
					Username = request.Username,
					Password = request.Password,
					ConnectionTimeout = request.ConnectionTimeout,
					SessionCloseTimeout = request.SessionCloseTimeout,
					MaxBufferedOutputLength = request.MaxBufferedOutputLength,
					TimeProvider = request.TimeProvider,
					Logger = request.Logger,
					OpenShell = request.OpenShell,
					OnSessionCloseAbandoned = request.OnSessionCloseAbandoned,
				},
				cancellationToken);
	}
}
