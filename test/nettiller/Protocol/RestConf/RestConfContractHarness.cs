// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The harness of the endpoint contract for RESTCONF: real runners, as <c>AddNetTiller</c> and <c>UseRestConfProtocol</c> register them, with every seam of <see cref="RecordingSinks"/>, over a loopback server.
/// </summary>
/// <remarks>
/// <para>
/// The endpoint request comes from the client of the package, whose exchange sends to <see cref="RestConfLoopbackServer.CreateHandler"/>. The work of the scenarios reads and replaces one data resource over the connection.
/// </para>
/// <para>
/// RESTCONF keeps no connection state and the package does not reuse leases, so the harness claims neither lease loss nor reuse. The test project references neither the resilience package, the policy engine nor the deny lists,
/// so their scenarios do not apply.
/// </para>
/// </remarks>
internal sealed class RestConfContractHarness : IEndpointContractHarness
{
	private readonly List<ServiceProvider> _providers = [];

	private readonly Meters _meters = new();

	private readonly SwitchableLeaseCoordinator _leases;

	private readonly RestConfLoopbackServer _server = new(TimeProvider.System);

	private readonly RestConfClient _client;

	private readonly DeviceCredentials _credentials = new("netops", "restconf-canary-password");

	private readonly Action<RestConfOptions>? _options;

	internal RestConfContractHarness(Action<RestConfOptions>? options = null)
	{
		_options = options;
		_leases = new SwitchableLeaseCoordinator(InProcessLeases());
		Sinks = new RecordingSinks(_meters);

		ServiceProvider services = Build();
		Runner = services.GetRequiredService<IDeviceOperationRunner>();
		Health = services.GetRequiredService<NetTillerHealth>();
		_client = (RestConfClient)services.GetRequiredService<IRestConfClient>();
		FailClosedRunner = Build(static options => options.AuditFailureMode = AuditFailureMode.FailClosed).GetRequiredService<IDeviceOperationRunner>();
		RunnerWithoutApprovalHook = Build(approvalHook: false).GetRequiredService<IDeviceOperationRunner>();
		RunnerWithRedactedOutput = Build(static options => options.RedactCommandOutput = true).GetRequiredService<IDeviceOperationRunner>();
	}

	internal RestConfClient Client => _client;

	internal RestConfLoopbackServer Server => _server;

	public EndpointContractCapabilities Capabilities { get; } = new() { CanLoseLeases = false, SupportsReuse = false };

	public IDeviceOperationRunner Runner { get; }

	public IDeviceOperationRunner FailClosedRunner { get; }

	public IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

	public IDeviceOperationRunner RunnerWithRedactedOutput { get; }

	public RecordingSinks Sinks { get; }

	public LoopbackDeviceBase Device => _server;

	public NetTillerHealth Health { get; }

	public DeviceCredentials OtherCredentials { get; } = new("netops", "restconf-canary-other");

	public DeviceOperationSpec ReadSpec { get; } = new() { Name = "restconf.get", Access = DeviceOperationAccess.Read, Summary = "restconf get /data/ietf-interfaces:interfaces" };

	public DeviceOperationSpec WriteSpec { get; } = new()
	{
		Name = "restconf.put",
		Access = DeviceOperationAccess.Write,
		Writes = [new() { Kind = WriteKind.Operation, Text = "restconf put /data/ietf-interfaces:interfaces" }],
	};

	public DeviceOperationSpec ControlSpec { get; } = new()
	{
		Name = "restconf.invoke",
		Access = DeviceOperationAccess.Control,
		Writes = [new() { Kind = WriteKind.Operation, Text = "restconf post /operations/example-ops:reboot" }],
	};

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static async (scope, cancellationToken) =>
	{
		RestConfConnection connection = scope.Connection<RestConfConnection>();
		RestConfMessage answer = await connection.SendAsync(HttpMethod.Get, Interfaces(connection), RestConfMessage.HeadersOf(), ReadOnlyMemory<byte>.Empty, cancellationToken);
		return $"{answer.StatusCode}";
	};

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static async (scope, cancellationToken) =>
	{
		RestConfConnection connection = scope.Connection<RestConfConnection>();
		scope.NoteWriteSent();
		RestConfMessage answer = await connection.SendAsync(
			HttpMethod.Put,
			Interfaces(connection),
			RestConfMessage.HeadersOf(("Content-Type", "application/yang-data+json")),
			"""{"ietf-interfaces:interfaces":{}}"""u8.ToArray(),
			cancellationToken);
		return $"{answer.StatusCode}";
	};

	internal DeviceTarget Target(string host) => new(host) { Credentials = _credentials, DeviceKey = host };

	public DeviceEndpointRequest NewRequest(string host) => _client.CreateEndpointRequest(Target(host));

	public ValueTask LoseLeasesAsync() => throw new NotSupportedException("The harness cannot cut a lease.");

	public void FailLeaseStore() => _leases.StoreFails = true;

	public async ValueTask DisposeAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync().ConfigureAwait(false);
		}

		Sinks.Dispose();
		_meters.Dispose();
	}

	private static string Interfaces(RestConfConnection connection) => RestConfResourcePath.Under(connection.RootPath, datastore: null, "ietf-interfaces:interfaces");

	// The in-process coordinator of a container of its own, which all runners of the harness then share.
	private IDeviceLeaseCoordinator InProcessLeases()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic");

		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider.GetRequiredService<IDeviceLeaseCoordinator>();
	}

	// A container of its own over the shared sinks, meters and leases.
	private ServiceProvider Build(Action<NetTillerOptions>? configure = null, bool approvalHook = true)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<RestConfExchangeFactory>((options, time) => new RestConfHttpExchange(_server.CreateHandler(), options, time));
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

		_ = services.AddLogging(logging => logging.AddProvider(Sinks.Logging).SetMinimumLevel(LogLevel.Trace));
		_ = services.AddNetTiller(options =>
		{
			options.DeviceType = "generic";
			options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
			configure?.Invoke(options);
		}).UseRestConfProtocol(options =>
		{
			options.RootPath = "/restconf";
			_options?.Invoke(options);
		});

		// The scenarios hold the one slot of a pool.
		_ = services.Configure<EndpointPoolOptions>(static pools => pools.Capacity[RestConfOptions.PROTOCOL_KEY] = 1);

		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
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
