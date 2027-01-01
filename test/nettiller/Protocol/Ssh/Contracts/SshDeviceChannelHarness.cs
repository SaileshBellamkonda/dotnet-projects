// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.NetTiller.Core.Endpoints;
using GoldBull.NetTiller.Testing.Contracts;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; the SSH package implements it.

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The neutral channel provider of a connection with a shell to the in-process server. A command asks the server for the behaviour of the remote end, and a forward goes to a TCP target of
/// this process that behaves the same way.
/// </summary>
internal sealed class SshDeviceChannelHarness : IDeviceChannelProviderContractHarness
{
	private const int BUDGET = 4;

	private const int FLOOD_BYTES = 64 * 1024;

	private static readonly TimeSpan _closeLimit = TimeSpan.FromSeconds(5);

	private readonly CarrierServer _server;

	private readonly IDeviceTransport _transport;

	private readonly Dictionary<DeviceChannelContractRemote, ForwardTarget> _targets;

	private SshDeviceChannelHarness(CarrierServer server, IDeviceTransport transport, Dictionary<DeviceChannelContractRemote, ForwardTarget> targets, IDeviceChannelProvider provider)
	{
		_server = server;
		_transport = transport;
		_targets = targets;
		Provider = provider;
	}

	// A forwarded connection is a socket that the SSH library carries: it closes the whole channel after the end of the input. The shell of the connection takes one channel of the budget.
	public DeviceChannelProviderContractCapabilities Capabilities { get; } = new() { ForwardSupportsHalfClose = false, ReservedChannels = 1 };

	public IDeviceChannelProvider Provider { get; }

	// The server counts the channels that clients asked it for, so a refused opening that sends a request shows up here.
	public long BytesSent => _server.ChannelRequests;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the server, the transport and the targets; a failed open disposes them here.")]
	internal static async Task<SshDeviceChannelHarness> OpenAsync(CancellationToken cancellationToken)
	{
		Dictionary<DeviceChannelContractRemote, ForwardTarget> targets = new[] { DeviceChannelContractRemote.Echo, DeviceChannelContractRemote.Greet, DeviceChannelContractRemote.Hold, DeviceChannelContractRemote.Flood }
			.ToDictionary(static remote => remote, static remote => new ForwardTarget(remote));
		int[] ports = [.. targets.Values.Select(static target => target.Port)];
		CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ForwardAllowed = (_, port) => ports.Contains(port) }, cancellationToken: cancellationToken);
		try
		{
			SshOptions options = SshHarness.Pinned(server);
			options.MaxConcurrentChannels = BUDGET;
			IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(SshHarness.Request(server, closeTimeout: _closeLimit), cancellationToken);
			IDeviceChannelProvider? provider = await new SshDeviceChannelCapabilityProvider().TryProvideAsync(new ContractCapabilityContext(transport), cancellationToken);
			return new SshDeviceChannelHarness(server, transport, targets, provider ?? throw new ContractViolationException("The SSH transport was offered no channel provider."));
		}
		catch
		{
			await server.DisposeAsync();
			foreach (ForwardTarget target in targets.Values)
			{
				target.Dispose();
			}

			throw;
		}
	}

	public DeviceChannelRequest Request(DeviceChannelKind kind, DeviceChannelContractRemote remote) => kind switch
	{
		DeviceChannelKind.Command => DeviceChannelRequest.ForCommand(Command(remote)),
		DeviceChannelKind.Forward => DeviceChannelRequest.ForForward(CarrierServer.HOST, _targets[remote].Port),
		_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The provider has no channel of this kind."),
	};

	public ValueTask LoseConnectionAsync(CancellationToken cancellationToken = default)
	{
		_ = _server.DisconnectAll();
		return ValueTask.CompletedTask;
	}

	public async ValueTask DisposeAsync()
	{
		await _transport.DisposeAsync();
		await _server.DisposeAsync();
		foreach (ForwardTarget target in _targets.Values)
		{
			target.Dispose();
		}
	}

	// The "hold" command of this server writes a line first, so the command that sends nothing and does not end is "cat" without input.
	private static string Command(DeviceChannelContractRemote remote) => remote switch
	{
		DeviceChannelContractRemote.Echo or DeviceChannelContractRemote.Hold => "cat",
		DeviceChannelContractRemote.Greet => "echo hello",
		DeviceChannelContractRemote.Flood => string.Create(CultureInfo.InvariantCulture, $"flood {FLOOD_BYTES}"),
		_ => "exit 7",
	};

	// A TCP server on the loopback interface that plays the remote end of a forwarded connection.
	private sealed class ForwardTarget : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		private readonly CancellationTokenSource _shutdown = new();

		private readonly ConcurrentBag<TcpClient> _clients = [];

		private readonly DeviceChannelContractRemote _remote;

		internal ForwardTarget(DeviceChannelContractRemote remote)
		{
			_remote = remote;
			_listener.Start();
			Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
			_ = Task.Run(AcceptAsync);
		}

		internal int Port { get; }

		public void Dispose()
		{
			_shutdown.Cancel();
			_listener.Dispose();
			foreach (TcpClient client in _clients)
			{
				client.Dispose();
			}

			_shutdown.Dispose();
		}

		private async Task AcceptAsync()
		{
			try
			{
				while (!_shutdown.IsCancellationRequested)
				{
					TcpClient client = await _listener.AcceptTcpClientAsync(_shutdown.Token);
					_clients.Add(client);
					_ = Task.Run(() => ServeAsync(client));
				}
			}
			catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
			{
				_ = ex;
			}
		}

		private async Task ServeAsync(TcpClient client)
		{
			try
			{
				NetworkStream stream = client.GetStream();
				switch (_remote)
				{
					case DeviceChannelContractRemote.Echo:
						await stream.CopyToAsync(stream, _shutdown.Token);
						break;
					case DeviceChannelContractRemote.Greet:
						await stream.WriteAsync("hello\n"u8.ToArray(), _shutdown.Token);
						break;
					case DeviceChannelContractRemote.Flood:
						await stream.WriteAsync(new byte[FLOOD_BYTES], _shutdown.Token);
						break;
					default:
						return;
				}

				client.Client.Shutdown(SocketShutdown.Send);
			}
			catch (Exception ex) when (ex is OperationCanceledException or SocketException or IOException or ObjectDisposedException)
			{
				_ = ex;
			}
		}
	}
}
