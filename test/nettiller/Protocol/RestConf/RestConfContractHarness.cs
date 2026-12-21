// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Loopback;
using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The harness of the endpoint contract for RESTCONF: real runners, as <c>AddNetTiller</c> and <c>UseRestConfProtocol</c> register them, with every seam of <see cref="RecordingSinks"/>, over a loopback server.
/// </summary>
/// <remarks>
/// <para>
/// The endpoint request comes from the client of the package, whose exchange sends to <see cref="RestConfLoopbackServer.CreateHandler"/>. Where a scenario runs <see cref="ReadSpec"/>, <see cref="WriteSpec"/> or
/// <see cref="ControlSpec"/> with its own work on an unchanged request, the runners (<see cref="RestConfContractRunner"/>) make the matching call of the client instead: a read, a replace or an operation invocation. An open
/// and a probe of an unchanged request are made by the open and the probe of the client. In every other case, such as a scenario that runs work over a held lease, changes the request or writes its own work, the work of
/// the harness or of the scenario runs over the connection of the client.
/// </para>
/// <para>
/// RESTCONF keeps no connection state and the package does not reuse leases, so the harness claims neither lease loss nor reuse. The test project references neither the resilience package, the policy engine nor the deny lists,
/// so their scenarios do not apply.
/// </para>
/// </remarks>
internal sealed class RestConfContractHarness : IEndpointContractHarness
{
	private const string DATA_PATH = "ietf-interfaces:interfaces";

	private const string OPERATION = "example-ops:reboot";

	private const string DATA = """{"ietf-interfaces:interfaces":{}}""";

	private readonly List<ServiceProvider> _providers = [];

	private readonly Meters _meters = new();

	private readonly SwitchableLeaseCoordinator _leases;

	private readonly RestConfLoopbackServer _server = new(TimeProvider.System);

	private readonly RestConfClient _client;

	private readonly DeviceCredentials _credentials = new("netops", "restconf-canary-password");

	private readonly Action<RestConfOptions>? _options;

	private readonly bool _overTcp;

	private readonly bool _oneSlot;

	private readonly Action<NetTillerOptions>? _core;

	private readonly Action<PayloadRedactionOptions>? _redaction;

	private IDeviceOperationRunner? _clientRunner;

	internal RestConfContractHarness(
		Action<RestConfOptions>? options = null, bool overTcp = false, bool oneSlot = true, Action<NetTillerOptions>? core = null, Action<PayloadRedactionOptions>? redaction = null)
	{
		_core = core;
		_redaction = redaction;
		_oneSlot = oneSlot;
		_options = options;
		_overTcp = overTcp;
		_server.Operations[OPERATION] = null;
		_leases = new SwitchableLeaseCoordinator(InProcessLeases());
		Sinks = new RecordingSinks(_meters);

		ServiceProvider services = Build(_core);
		_clientRunner = services.GetRequiredService<IDeviceOperationRunner>();
		Runner = Wrap(services);
		Health = services.GetRequiredService<NetTillerHealth>();
		_client = (RestConfClient)services.GetRequiredService<IRestConfClient>();
		FailClosedRunner = Wrap(Build(static options => options.AuditFailureMode = AuditFailureMode.FailClosed));
		RunnerWithoutApprovalHook = Wrap(Build(approvalHook: false));
		RunnerWithRedactedOutput = Wrap(Build(static options => options.RedactCommandOutput = true));
	}

	internal RestConfClient Client => _client;

	/// <summary>Gets the runner of the container of the client, which makes no call of the client for an open of its request.</summary>
	internal IDeviceOperationRunner ClientRunner => _clientRunner!;

	internal RestConfLoopbackServer Server => _server;

	/// <summary>Gets the number of operations, opens and probes of the scenarios that a call of the client made.</summary>
	internal int ClientCalls { get; private set; }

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

	// RESTCONF states no operation as a control: an invocation is a write.
	public DeviceOperationSpec ControlSpec { get; } = new()
	{
		Name = "restconf.invoke",
		Access = DeviceOperationAccess.Write,
		Writes = [new() { Kind = WriteKind.Operation, Text = "restconf post /operations/example-ops:reboot" }],
	};

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static async (scope, cancellationToken) =>
	{
		RestConfConnection connection = scope.Connection<RestConfConnection>();
		RestConfMessage answer = await connection.SendAsync(HttpMethod.Get, Interfaces(connection), RestConfMessage.HeadersOf(), ReadOnlyMemory<byte>.Empty, cancellationToken);
		return $"status-{answer.StatusCode}";
	};

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static async (scope, cancellationToken) =>
	{
		RestConfConnection connection = scope.Connection<RestConfConnection>();
		scope.NoteWriteSent();
		RestConfMessage answer = await connection.SendAsync(
			HttpMethod.Put,
			Interfaces(connection),
			RestConfMessage.HeadersOf(("Content-Type", "application/yang-data+json")),
			Encoding.UTF8.GetBytes(DATA),
			cancellationToken);
		return $"status-{answer.StatusCode}";
	};

	internal DeviceTarget Target(string host) => new(host) { Credentials = _credentials, DeviceKey = host };

	public DeviceEndpointRequest NewRequest(string host) => _client.CreateEndpointRequest(Target(host));

	// Whether an open or a probe that a scenario asks for is one the client makes itself: the request is its own. It is counted as a call of the client.
	internal bool IsClientRequest(DeviceEndpointRequest request)
	{
		if (request != _client.CreateEndpointRequest(request.Target))
		{
			return false;
		}

		ClientCalls++;
		return true;
	}

	// The call of the client that is the operation a scenario asks for, or null: it is one when the request is the client's own, the work is the harness's and the spec is one of the harness, dry run or not. A scenario that changed
	// any of them asks for something that no method of the client does.
	internal Func<IRestConfClient, CancellationToken, Task<RestConfResponse>>? ClientCall(DeviceEndpointRequest request, DeviceOperationSpec spec, object work)
	{
		if ((!ReferenceEquals(work, ReadWork) && !ReferenceEquals(work, WriteWork)) || request != _client.CreateEndpointRequest(request.Target))
		{
			return null;
		}

		DeviceOperationSpec asked = spec with { DryRun = false, PlannedText = null };
		DeviceTarget target = request.Target;
		bool dryRun = spec.DryRun;
		Func<IRestConfClient, CancellationToken, Task<RestConfResponse>>? call =
			asked == ReadSpec ? (client, token) => client.GetAsync(target, new() { Path = DATA_PATH, DryRun = dryRun }, token)
			: asked == WriteSpec ? (client, token) => client.PutAsync(target, new() { Path = DATA_PATH, Body = new() { Encoding = RestConfEncoding.Json, Content = DATA }, DryRun = dryRun }, token)
			: asked == ControlSpec ? (client, token) => client.InvokeOperationAsync(target, new() { Path = OPERATION, DryRun = dryRun }, token)
			: null;
		if (call is not null)
		{
			ClientCalls++;
		}

		return call;
	}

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

	private static string Interfaces(RestConfConnection connection) => RestConfResourcePath.Under(connection.RootPath, datastore: null, DATA_PATH);

	private RestConfContractRunner Wrap(ServiceProvider provider) => new(provider.GetRequiredService<IDeviceOperationRunner>(), provider.GetRequiredService<IRestConfClient>(), this);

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
		if (!_overTcp)
		{
			_ = services.AddSingleton<RestConfExchangeFactory>((options, time, authentication) => new RestConfHttpExchange(_server.CreateHandler(), options, time, authentication));
		}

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

			// The redaction scenario gives its credentials a certificate that is no PEM, to see that it shows nowhere; the harness authenticates with the password, which every set of its credentials holds.
			options.AuthenticationMode = RestConfAuthenticationMode.Basic;
			_options?.Invoke(options);
		});

		if (_redaction is not null)
		{
			_ = services.Configure(_redaction);
		}

		// The scenarios hold the one slot of a pool.
		if (_oneSlot)
		{
			_ = services.Configure<EndpointPoolOptions>(static pools => pools.Capacity[RestConfOptions.PROTOCOL_KEY] = 1);
		}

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
