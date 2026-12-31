// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Runs the channel provider contract against the SSH package and the in-process server: the connection is opened through the factory of the package and the provider is the one the shell
/// transport hands out (the one a lease receives).
/// </summary>
/// <remarks>
/// The in-process server understands a few commands (<c>echo</c>, <c>cat</c>, <c>exit</c>, <c>flood</c>, <c>hold</c>), has no separate standard error and reports no signal, and forwards to a
/// loopback echo service that a scenario starts.
/// </remarks>
internal sealed class SshChannelProviderContractHarness : ISshChannelProviderContractHarness
{
	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(5);

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the server and the transport; on a failed open the server is disposed here.")]
	public async ValueTask<ISshChannelProviderContractSession> OpenAsync(int maxConcurrentChannels, CancellationToken cancellationToken)
	{
		DeviceTarget device = new();
		CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = device.IsForwardAllowed }, cancellationToken: cancellationToken);
		try
		{
			SshOptions options = SshHarness.Pinned(server);
			options.MaxConcurrentChannels = maxConcurrentChannels;
			IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(SshHarness.Request(server, closeTimeout: _closeLimit), cancellationToken);
			SshShellTransport shell = (SshShellTransport)transport;
			return new Session(server, shell, device);
		}
		catch
		{
			await server.DisposeAsync();
			device.Dispose();
			throw;
		}
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;

	private sealed class DeviceTarget : ISshChannelContractDevice, IDisposable
	{
		private LoopbackTarget? _echo;

		private int _allowedPort;

		public CarrierServer? Server { get; set; }

		public string HoldCommand => "hold";

		public string CatCommand => "cat";

		public int? ChannelRequestsSeen => Server?.ChannelRequests;

		public SshChannelTarget RefusedTarget { get; } = new(CarrierServer.HOST, 9);

		public string EchoCommand(string text) => $"echo {text}";

		public string ExitCommand(int status) => string.Create(CultureInfo.InvariantCulture, $"exit {status}");

		public string FloodCommand(int bytes) => string.Create(CultureInfo.InvariantCulture, $"flood {bytes}");

		public string? OutputAndErrorCommand(int status) => null;

		public string? SignalCommand(string signal) => null;

		public ValueTask<SshChannelTarget?> StartTcpEchoServiceAsync(CancellationToken cancellationToken)
		{
			_echo ??= new LoopbackTarget(echo: true);
			Volatile.Write(ref _allowedPort, _echo.Port);
			return ValueTask.FromResult<SshChannelTarget?>(new SshChannelTarget(CarrierServer.HOST, _echo.Port));
		}

		public bool IsForwardAllowed(string host, int port) => port == Volatile.Read(ref _allowedPort);

		public void Dispose() => _echo?.Dispose();
	}

	private sealed class Session : ISshChannelProviderContractSession
	{
		private readonly CarrierServer _server;

		private readonly SshShellTransport _shell;

		private readonly DeviceTarget _device;

		internal Session(CarrierServer server, SshShellTransport shell, DeviceTarget device)
		{
			_server = server;
			_shell = shell;
			_device = device;
			_device.Server = server;
		}

		public ISshChannelProvider Provider => _shell.Channels;

		public ISshChannelContractDevice Device => _device;

		public async ValueTask EndLeaseAsync(CancellationToken cancellationToken) => await _shell.DisposeAsync();

		public async ValueTask DisposeAsync()
		{
			await _shell.DisposeAsync();
			await _server.DisposeAsync();
			_device.Dispose();
		}
	}
}
