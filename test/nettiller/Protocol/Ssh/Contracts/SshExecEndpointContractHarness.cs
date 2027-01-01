// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

#pragma warning disable GBNP0005 // the harness runs over the experimental channel contract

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
	internal static async Task<SshExecEndpointContractHarness> CreateAsync(CancellationToken cancellationToken = default)
	{
		LineEchoDevice device = new();
		CarrierServerOptions options = new() { ExecHandler = (channel, command, stopping) => Serve(device, channel, command, stopping) };
		options.Accounts[OTHER_USER] = OTHER_PASSWORD;

		return new SshExecEndpointContractHarness(device, await CarrierServer.StartAsync(options, cancellationToken: cancellationToken));
	}

	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync().ConfigureAwait(false);
		await _server.DisposeAsync();
	}

	// The server side of one exec channel: each line that arrives is answered.
	[SuppressMessage("Usage", "RCS1210:Return completed task instead of returning null", Justification = "Null says that the command is not one of this handler.")]
	private static Task? Serve(LineEchoDevice device, LibraryChannel channel, string command, CancellationToken stopping)
	{
		if (!string.Equals(command, COMMAND, StringComparison.Ordinal))
		{
			return null;
		}

		device.Connected();
		return Task.Run(() => AnswerAsync(device, channel, stopping), CancellationToken.None);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel or of the connection ends the program, however it shows.")]
	private static async Task AnswerAsync(LineEchoDevice device, LibraryChannel channel, CancellationToken stopping)
	{
		List<byte> pending = [];
		byte[] buffer = new byte[16 * 1024];
		try
		{
			int read;
			while ((read = await channel.Stream.ReadAsync(buffer, stopping).ConfigureAwait(false)) > 0)
			{
				pending.AddRange(buffer.AsSpan(0, read));
				for (int end = pending.IndexOf((byte)'\n'); end >= 0; end = pending.IndexOf((byte)'\n'))
				{
					string line = Encoding.UTF8.GetString([.. pending[..end]]);
					pending.RemoveRange(0, end + 1);
					_ = await ServerChannel.TryWriteAsync(channel, device.Answer(line) + "\n", stopping).ConfigureAwait(false);
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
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
