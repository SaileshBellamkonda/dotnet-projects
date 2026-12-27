// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The harness of the endpoint contract for NETCONF: real runners, as <c>AddNetTiller</c> and <c>UseNetConfProtocol</c> register them, with every seam of <see cref="RecordingSinks"/>. The connector of the package is
/// replaced by one that opens an <see cref="InMemoryChannelPair"/> with <see cref="NetConfLoopbackServer"/> on its server end.
/// </summary>
/// <remarks>
/// NETCONF is connection-oriented, locks, commits and plans a dry run, and has no streams. The test project references neither the resilience package, the policy engine nor the deny lists, so their scenarios do not apply.
/// </remarks>
[SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Justification = "The harness disposes them in DisposeAsync.")]
internal sealed class NetConfContractHarness : IEndpointContractHarness
{
	private readonly List<ServiceProvider> _providers = [];

	private readonly Meters _meters = new();

	private readonly SwitchableLeaseCoordinator _leases;

	private readonly LoopbackConnector _connector = new();

	private readonly NetConfClient _client;

	internal NetConfContractHarness()
	{
		_leases = new SwitchableLeaseCoordinator(InProcessLeases());
		Sinks = new RecordingSinks(_meters);

		ServiceProvider services = Build();
		Runner = services.GetRequiredService<IDeviceOperationRunner>();
		Health = services.GetRequiredService<NetTillerHealth>();
		_client = (NetConfClient)services.GetRequiredService<INetConfClient>();
		FailClosedRunner = RunnerOf(Build(static options => options.AuditFailureMode = AuditFailureMode.FailClosed));
		RunnerWithoutApprovalHook = RunnerOf(Build(approvalHook: false));
		RunnerWithRedactedOutput = RunnerOf(Build(static options => options.RedactCommandOutput = true));
	}

	public EndpointContractCapabilities Capabilities { get; } = new();

	public IDeviceOperationRunner Runner { get; }

	public IDeviceOperationRunner FailClosedRunner { get; }

	public IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

	public IDeviceOperationRunner RunnerWithRedactedOutput { get; }

	public RecordingSinks Sinks { get; }

	public LoopbackDeviceBase Device => _connector.Server;

	/// <summary>Gets the device with its switches, such as <see cref="NetConfLoopbackServer.Inject"/> and <see cref="NetConfLoopbackServer.SetReply"/>.</summary>
	internal NetConfLoopbackServer Server => _connector.Server;

	/// <summary>Gets the clock of the device, which the test moves.</summary>
	internal ManualTimeProvider Clock => _connector.Clock;

	public NetTillerHealth Health { get; }

	public DeviceCredentials OtherCredentials { get; } = new("netops") { ClientCertificatePem = "netconf-canary-other-certificate", ClientCertificateKeyPem = "netconf-canary-other-key" };

	public DeviceOperationSpec ReadSpec { get; } = new() { Name = "netconf.get", Access = DeviceOperationAccess.Read, Summary = "netconf get running *" };

	public DeviceOperationSpec WriteSpec { get; } = new()
	{
		Name = "netconf.apply-change",
		Access = DeviceOperationAccess.Write,
		Writes = [new() { Kind = WriteKind.Operation, Text = "netconf edit-config candidate system" }],
	};

	public DeviceOperationSpec ControlSpec { get; } = new()
	{
		Name = "netconf.kill-session",
		Access = DeviceOperationAccess.Control,
		Writes = [new() { Kind = WriteKind.Operation, Text = "netconf kill-session" }],
	};

	// The work sends an rpc over the session of the lease, which the package does not have yet.
	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static (_, _) => throw new NotImplementedException();

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static (_, _) => throw new NotImplementedException();

	private DeviceCredentials Credentials { get; } = new("netops") { ClientCertificatePem = "netconf-canary-certificate", ClientCertificateKeyPem = "netconf-canary-key" };

	public DeviceEndpointRequest NewRequest(string host) => _client.CreateEndpointRequest(new(host) { Credentials = Credentials, DeviceKey = host });

	public ValueTask LoseLeasesAsync() => _leases.LoseAllAsync();

	public void FailLeaseStore() => _leases.StoreFails = true;

	public async ValueTask DisposeAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync().ConfigureAwait(false);
		}

		await _connector.DisposeAsync().ConfigureAwait(false);
		Sinks.Dispose();
		_meters.Dispose();
	}

	private static IDeviceOperationRunner RunnerOf(ServiceProvider provider) => provider.GetRequiredService<IDeviceOperationRunner>();

	// The in-process coordinator of a container of its own, which all runners of the harness then share.
	private IDeviceLeaseCoordinator InProcessLeases()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic");

		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider.GetRequiredService<IDeviceLeaseCoordinator>();
	}

	// A container of its own over the shared sinks, meters, leases and device.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The logger factory holds nothing to release.")]
	private ServiceProvider Build(Action<NetTillerOptions>? configure = null, bool approvalHook = true)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<INetConfConnector>(_connector);
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(_leases);
		_ = services.AddSingleton(Sinks.Audit);
		_ = services.AddSingleton(Sinks.Policy);
		_ = services.AddSingleton(Sinks.WriteGate);
		_ = services.AddSingleton(Sinks.Guard);
		_ = services.AddSingleton(Sinks.Transcripts);
		if (approvalHook)
		{
			_ = services.AddSingleton(Sinks.Approval);
		}

		_ = services.AddSingleton<ILoggerFactory>(new SinkLoggerFactory(Sinks.Logging)).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		_ = services.AddNetTiller(options =>
		{
			options.DeviceType = "generic";
			options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
			configure?.Invoke(options);
		}).UseNetConfProtocol();

		// The scenarios hold the one slot of a pool.
		_ = services.Configure<EndpointPoolOptions>(static pools => pools.Capacity[NetConfOptions.PROTOCOL_KEY] = 1);

		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	// Opens one channel pair for each connect, with the server on its far end.
	private sealed class LoopbackConnector : INetConfConnector, IAsyncDisposable
	{
		private readonly Lock _gate = new();

		private readonly List<InMemoryChannelPair> _pairs = [];

		private readonly List<Task> _serving = [];

		internal LoopbackConnector() => Server = new(Clock);

		internal ManualTimeProvider Clock { get; } = new();

		internal NetConfLoopbackServer Server { get; }

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connector keeps each pair and disposes it.")]
		public ValueTask<Stream> ConnectAsync(DeviceEndpointConnectContext context, CancellationToken cancellationToken = default)
		{
			cancellationToken.ThrowIfCancellationRequested();
			InMemoryChannelPair pair = new(DeviceChannelKind.Service, faults: Server.ChannelFaults);
			lock (_gate)
			{
				_pairs.Add(pair);

				// The session outlives the connect and its token.
				_serving.Add(Server.ServeAsync(pair.ServerStream, CancellationToken.None));
			}

			return ValueTask.FromResult(pair.Channel.Stream);
		}

		public async ValueTask DisposeAsync()
		{
			InMemoryChannelPair[] pairs;
			Task[] serving;
			lock (_gate)
			{
				pairs = [.. _pairs];
				serving = [.. _serving];
			}

			foreach (InMemoryChannelPair pair in pairs)
			{
				await pair.DisposeAsync().ConfigureAwait(false);
			}

			await Task.WhenAll(serving).ConfigureAwait(false);
		}
	}

	// The logging package is no reference of this project, so the recording provider is put behind a factory of its own. A logger of the provider takes every level.
	private sealed class SinkLoggerFactory(ILoggerProvider sink) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => sink.CreateLogger(categoryName);

		public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

		public void Dispose()
		{
		}
	}

	// The meters of the runners of one harness, so that the sinks of a test hear no other test.
	private sealed class Meters : IMeterFactory
	{
		private readonly Lock _gate = new();

		private readonly List<Meter> _created = [];

		public Meter Create(MeterOptions options)
		{
			options.Scope = this;
			Meter meter = new(options);
			lock (_gate)
			{
				_created.Add(meter);
			}

			return meter;
		}

		public void Dispose()
		{
			lock (_gate)
			{
				foreach (Meter meter in _created)
				{
					meter.Dispose();
				}

				_created.Clear();
			}
		}
	}
}
