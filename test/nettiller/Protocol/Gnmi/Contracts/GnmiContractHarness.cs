// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the harness serves the experimental endpoint contract

using System.Collections.Concurrent;
using System.Security.Cryptography.X509Certificates;

using GoldBull.NetTiller.Governance.DenyLists;
using GoldBull.NetTiller.Protocol.Gnmi.Loopback;

using Google.Protobuf;

namespace GoldBull.NetTiller.Protocol.Gnmi.Contracts;

/// <summary>
/// The calls of gNMI that the harness and its operations make. The package has no such seam yet; its client is to declare and implement it, and this declaration goes then.
/// </summary>
internal interface IGnmiExchange : IAsyncDisposable
{
	Task<global::Gnmi.CapabilityResponse> CapabilitiesAsync(global::Gnmi.CapabilityRequest request, CancellationToken cancellationToken);

	Task<global::Gnmi.GetResponse> GetAsync(global::Gnmi.GetRequest request, CancellationToken cancellationToken);

	Task<global::Gnmi.SetResponse> SetAsync(global::Gnmi.SetRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// The harness of the endpoint contract for gNMI: real runners, as <c>AddNetTiller</c> and <c>UseGnmiProtocol</c> register them, with every seam of <see cref="RecordingSinks"/>, and <see cref="GnmiLoopbackServer"/> as the device.
/// </summary>
/// <remarks>
/// gNMI keeps its connection, takes no lock and plans a dry run without asking the device. The test project references neither the resilience package nor the policy engine, so their scenarios do not apply.
/// A request cannot be made while the package has no client, so every scenario that applies fails for that reason, the ones that would end before a connection too.
/// </remarks>
[SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Justification = "The harness disposes them in DisposeAsync.")]
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The meter factory belongs to the provider that made it, which the harness disposes.")]
internal sealed class GnmiContractHarness : IEndpointContractHarness
{
	private const string NO_CLIENT = "The gNMI package has no client yet: nothing implements IGnmiExchange.";

	private const string HOSTNAME_INTENT = "/system/config/hostname";

	private readonly List<ServiceProvider> _providers = [];

	private readonly GnmiLoopbackServer _server;

	private readonly IMeterFactory _meters;

	private readonly LosableLeases _leases;

	private GnmiContractHarness(GnmiLoopbackServer server)
	{
		_server = server;
		_meters = Provider(new ServiceCollection().AddMetrics()).GetRequiredService<IMeterFactory>();
		_leases = new LosableLeases(InProcessLeases());
		Sinks = new RecordingSinks(_meters);

		ServiceProvider services = Build();
		Runner = RunnerOf(services);
		Health = services.GetRequiredService<NetTillerHealth>();
		FailClosedRunner = RunnerOf(Build(static options => options.AuditFailureMode = AuditFailureMode.FailClosed));
		RunnerWithoutApprovalHook = RunnerOf(Build(approvalHook: false));
		RunnerWithRedactedOutput = RunnerOf(Build(static options => options.RedactCommandOutput = true));
		RunnerWithDenyLists = RunnerOf(Build(denyLists: true));
	}

	public EndpointContractCapabilities Capabilities { get; } = new();

	public IDeviceOperationRunner Runner { get; }

	public IDeviceOperationRunner FailClosedRunner { get; }

	public IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

	public IDeviceOperationRunner RunnerWithRedactedOutput { get; }

	public IDeviceOperationRunner RunnerWithDenyLists { get; }

	public RecordingSinks Sinks { get; }

	public LoopbackDeviceBase Device => _server.Recorder;

	public NetTillerHealth Health { get; }

	public DeviceCredentials OtherCredentials { get; } = new("netops", "gnmi-canary-other-password") { Token = "gnmi-canary-other-token" };

	public DeviceOperationSpec ReadSpec { get; } = new() { Name = "gnmi.get", Access = DeviceOperationAccess.Read, Summary = $"gnmi get {HOSTNAME_INTENT}" };

	public DeviceOperationSpec WriteSpec { get; } = new()
	{
		Name = "gnmi.set",
		Access = DeviceOperationAccess.Write,
		Writes = [new() { Kind = WriteKind.Operation, Text = $"gnmi set {HOSTNAME_INTENT}" }],
	};

	public DeviceOperationSpec ControlSpec { get; } = new()
	{
		Name = "gnoi.system.reboot",
		Access = DeviceOperationAccess.Control,
		Writes = [new() { Kind = WriteKind.Operation, Text = "gnoi reboot system method=cold" }],
	};

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static async (scope, token) =>
		(await scope.Connection<IGnmiExchange>().GetAsync(new global::Gnmi.GetRequest { Path = { Hostname() }, Encoding = global::Gnmi.Encoding.JsonIetf }, token)).ToString();

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static async (scope, token) =>
	{
		global::Gnmi.SetRequest request = new() { Update = { new global::Gnmi.Update { Path = Hostname(), Val = new global::Gnmi.TypedValue { JsonIetfVal = ByteString.CopyFromUtf8("\"r2\"") } } } };
		scope.NoteWriteSent();
		return (await scope.Connection<IGnmiExchange>().SetAsync(request, token)).ToString();
	};

	private DeviceCredentials Credentials { get; } = new("netops", "gnmi-canary-password");

	/// <summary>Starts the device and composes the runners over it.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>The harness.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness disposes the server.")]
	internal static async Task<GnmiContractHarness> StartAsync(CancellationToken cancellationToken)
	{
		GnmiLoopbackServer server = await GnmiLoopbackServer.StartAsync(cancellationToken: cancellationToken);
		try
		{
			return new GnmiContractHarness(server);
		}
		catch
		{
			await server.DisposeAsync();
			throw;
		}
	}

	/// <inheritdoc/>
	/// <exception cref="NotImplementedException">The package has no client yet.</exception>
	public DeviceEndpointRequest NewRequest(string host)
	{
		// Asked for here and not at the connect, so that no scenario passes on a refusal that ends before a connection.
		Func<Uri, X509Certificate2, DeviceCredentials, IGnmiExchange> open = ExchangeFactory();

		// The host names the device and is what a span carries; the connect step dials the loopback address whatever it is.
		return new DeviceEndpointRequest
		{
			Target = new DeviceTarget(host, _server.Port, Credentials: Credentials, DeviceKey: host),
			Descriptor = GnmiEndpoints.Gnmi,
			Connect = async (context, token) =>
			{
				IGnmiExchange exchange = open(_server.Address, _server.Certificates.Server, context.Credentials);
				try
				{
					_ = await exchange.CapabilitiesAsync(new global::Gnmi.CapabilityRequest(), token);
					return new DeviceEndpointConnection(exchange, new DeviceEndpointInfo());
				}
				catch
				{
					await exchange.DisposeAsync();
					throw;
				}
			},
		};
	}

	public ValueTask LoseLeasesAsync() => _leases.LoseAllAsync();

	public void FailLeaseStore() => _leases.StoreFails = true;

	public async ValueTask DisposeAsync()
	{
		Sinks.Dispose();
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}

		await _server.DisposeAsync();
	}

	// The exchange over a channel to the address, which accepts the given certificate and no other. The client of the package is to supply it.
	private static Func<Uri, X509Certificate2, DeviceCredentials, IGnmiExchange> ExchangeFactory() => throw new NotImplementedException(NO_CLIENT);

	private static global::Gnmi.Path Hostname() => new() { Elem = { new global::Gnmi.PathElem { Name = "system" }, new global::Gnmi.PathElem { Name = "config" }, new global::Gnmi.PathElem { Name = "hostname" } } };

	private static IDeviceOperationRunner RunnerOf(ServiceProvider provider) => provider.GetRequiredService<IDeviceOperationRunner>();

	private ServiceProvider Provider(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	// The in-process coordinator of a container of its own, which all runners of the harness then share.
	private IDeviceLeaseCoordinator InProcessLeases()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic");
		return Provider(services).GetRequiredService<IDeviceLeaseCoordinator>();
	}

	// A container of its own over the shared sinks, meters, leases and device.
	private ServiceProvider Build(Action<NetTillerOptions>? configure = null, bool approvalHook = true, bool denyLists = false)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(_meters);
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

		_ = services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Sinks.Logging));
		INetTillerBuilder builder = services.AddNetTiller(options =>
		{
			options.DeviceType = "generic";
			options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
			configure?.Invoke(options);
		}).UseGnmiProtocol();

		// Registered as a host registers it: the control operation of the harness is refused only when the package itself declares it dangerous.
		if (denyLists)
		{
			_ = builder.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
		}

		// The scenarios hold the one slot of a pool.
		_ = services.Configure<EndpointPoolOptions>(static pools => pools.Capacity[GnmiEndpoints.Gnmi.Key] = 1);

		return Provider(services);
	}

	// Leases that a test can lose and whose store can fail, as a shared coordinator fails: a request that fails open is still granted. The double of the test kit is internal and grants this project nothing.
	private sealed class LosableLeases(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
	{
		private readonly ConcurrentQueue<CancellationTokenSource> _granted = new();

		public bool StoreFails { get; set; }

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "A token source without a timer holds nothing to release.")]
		public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			if (StoreFails && request.FailurePolicy != DeviceLeaseFailurePolicy.FailOpen)
			{
				throw new DeviceLeaseStoreException("The lease store of the test fails.");
			}

			DeviceLease lease = await inner.AcquireAsync(request, cancellationToken);
			CancellationTokenSource lost = new();
			_granted.Enqueue(lost);
			return new DeviceLease(lease.Key, lease.Slots, lease.FenceToken, lease.DisposeAsync, lost.Token);
		}

		public async ValueTask LoseAllAsync()
		{
			foreach (CancellationTokenSource lost in _granted)
			{
				await lost.CancelAsync();
			}
		}
	}
}
