// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the harness serves the experimental endpoint contract

using System.Diagnostics.Metrics;
using System.Net;

using GoldBull.NetTiller.Protocol.Snmp.Loopback;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// The calls of SNMP that the operations of the harness make over a connection. The package has no such seam yet; its client is to declare and implement it, and this declaration goes then.
/// </summary>
internal interface ISnmpExchange : IAsyncDisposable
{
	Task<IReadOnlyList<SnmpVarBind>> GetAsync(IReadOnlyList<SnmpOid> oids, CancellationToken cancellationToken);

	Task<IReadOnlyList<SnmpVarBind>> SetAsync(IReadOnlyList<SnmpVarBind> varBinds, CancellationToken cancellationToken);
}

/// <summary>
/// The harness of the endpoint contract for SNMP: real runners, as <c>AddNetTiller</c> and <c>UseSnmpProtocol</c> register them, with every seam of <see cref="RecordingSinks"/>, and <see cref="LoopbackSnmpAgent"/> as the device.
/// </summary>
/// <remarks>
/// <para>
/// SNMP runs over UDP and keeps no connection state: every operation is guarded, nothing is reused, and a lease stands for no connection that could be lost. The harness therefore claims neither lease loss nor reuse.
/// The test project references neither the resilience package, the policy engine nor the deny lists, so their scenarios do not apply.
/// </para>
/// <para>
/// A request cannot be made while the package has no exchange, so every scenario that applies fails for that reason, the ones that would end before a connection too.
/// </para>
/// </remarks>
[SuppressMessage("Reliability", "CA1001:Types that own disposable fields should be disposable", Justification = "The harness disposes them in DisposeAsync.")]
internal sealed class SnmpContractHarness : IEndpointContractHarness
{
	private const string NO_EXCHANGE = "The SNMP client is a stub: nothing implements ISnmpExchange.";

	// sysDescr.0 and sysContact.0 (RFC 3418).
	private const string SYS_DESCR = "1.3.6.1.2.1.1.1.0";

	private const string SYS_CONTACT = "1.3.6.1.2.1.1.4.0";

	private readonly List<ServiceProvider> _providers = [];

	private readonly LoopbackSnmpAgent _agent = new();

	private readonly Meters _meters = new();

	private readonly FailingStoreLeases _leases;

	private readonly DeviceEndpointDescriptor _descriptor;

	private readonly DeviceCredentials _credentials = new(Password: "snmp-canary-community");

	internal SnmpContractHarness()
	{
		_leases = new FailingStoreLeases(InProcessLeases());
		Sinks = new RecordingSinks(_meters);

		ServiceProvider services = Build();
		Runner = RunnerOf(services);
		Health = services.GetRequiredService<NetTillerHealth>();
		_descriptor = services.GetRequiredService<IDeviceEndpointRegistry>().Descriptors.Single();
		FailClosedRunner = RunnerOf(Build(static options => options.AuditFailureMode = AuditFailureMode.FailClosed));
		RunnerWithoutApprovalHook = RunnerOf(Build(approvalHook: false));
		RunnerWithRedactedOutput = RunnerOf(Build(static options => options.RedactCommandOutput = true));
	}

	public EndpointContractCapabilities Capabilities { get; } = new() { CanLoseLeases = false, SupportsReuse = false };

	public IDeviceOperationRunner Runner { get; }

	public IDeviceOperationRunner FailClosedRunner { get; }

	public IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

	public IDeviceOperationRunner RunnerWithRedactedOutput { get; }

	public RecordingSinks Sinks { get; }

	public LoopbackDeviceBase Device => _agent;

	public NetTillerHealth Health { get; }

	public DeviceCredentials OtherCredentials { get; } = new(Password: "snmp-canary-other-community");

	public DeviceOperationSpec ReadSpec { get; } = new() { Name = "snmp.get", Access = DeviceOperationAccess.Read, Summary = $"snmp get {SYS_DESCR}" };

	public DeviceOperationSpec WriteSpec { get; } = new()
	{
		Name = "snmp.set",
		Access = DeviceOperationAccess.Write,
		Writes = [new() { Kind = WriteKind.Operation, Text = $"snmp set {SYS_CONTACT} count=1" }],
	};

	// SNMP states no operation as a control: it is a set.
	public DeviceOperationSpec ControlSpec { get; } = new()
	{
		Name = "snmp.set",
		Access = DeviceOperationAccess.Write,
		Writes = [new() { Kind = WriteKind.Operation, Text = $"snmp set {SYS_CONTACT} count=1" }],
	};

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static async (scope, cancellationToken) =>
		Text(await scope.Connection<ISnmpExchange>().GetAsync([new SnmpOid(SYS_DESCR)], cancellationToken));

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static async (scope, cancellationToken) =>
	{
		scope.NoteWriteSent();
		return Text(await scope.Connection<ISnmpExchange>().SetAsync([new SnmpVarBind(new SnmpOid(SYS_CONTACT), new SnmpValue("operator"))], cancellationToken));
	};

	/// <inheritdoc/>
	/// <exception cref="NotImplementedException">The package has no exchange yet.</exception>
	public DeviceEndpointRequest NewRequest(string host)
	{
		// Asked for here and not at the connect, so that no scenario passes on a refusal that ends before a connection.
		Func<IPEndPoint, DeviceCredentials, ISnmpExchange> open = ExchangeFactory();

		// The host names the device and is what a span carries; the connect step dials the loopback agent whatever it is.
		return new DeviceEndpointRequest
		{
			Target = new DeviceTarget(host, _agent.EndPoint.Port, Credentials: _credentials, DeviceKey: host),
			Descriptor = _descriptor,
			Connect = (context, _) => ValueTask.FromResult(new DeviceEndpointConnection(open(_agent.EndPoint, context.Credentials), new DeviceEndpointInfo())),
		};
	}

	public ValueTask LoseLeasesAsync() => throw new NotSupportedException("The harness cannot cut a lease.");

	public void FailLeaseStore() => _leases.StoreFails = true;

	public async ValueTask DisposeAsync()
	{
		Sinks.Dispose();
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync();
		}

		await _agent.DisposeAsync();
		_meters.Dispose();
	}

	// The exchange with the agent at the address. The client of the package is to supply it.
	private static Func<IPEndPoint, DeviceCredentials, ISnmpExchange> ExchangeFactory() => throw new NotImplementedException(NO_EXCHANGE);

	private static string Text(IReadOnlyList<SnmpVarBind> varBinds) => string.Join('\n', varBinds);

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
	private ServiceProvider Build(Action<NetTillerOptions>? configure = null, bool approvalHook = true)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(_meters);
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

		// The logging abstractions are all the test project has, so the recording provider is wired up by hand.
		_ = services.AddSingleton<ILoggerFactory>(_ => new RecordingLoggerFactory(Sinks.Logging));
		_ = services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		_ = services.AddNetTiller(options =>
		{
			options.DeviceType = "generic";
			options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
			configure?.Invoke(options);
		}).UseSnmpProtocol();

		// The scenarios hold the one slot of a pool.
		_ = services.Configure<EndpointPoolOptions>(pools => pools.Capacity["snmp"] = 1);

		return Provider(services);
	}

	// Leases whose store can fail, as that of a shared coordinator does: a request that fails open is still granted. The double of the test kit is internal and grants this project nothing.
	private sealed class FailingStoreLeases(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
	{
		public bool StoreFails { get; set; }

		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) =>
			StoreFails && request.FailurePolicy != DeviceLeaseFailurePolicy.FailOpen
				? throw new DeviceLeaseStoreException("The lease store of the test fails.")
				: inner.AcquireAsync(request, cancellationToken);
	}

	private sealed class RecordingLoggerFactory(ILoggerProvider provider) : ILoggerFactory
	{
		public ILogger CreateLogger(string categoryName) => provider.CreateLogger(categoryName);

		public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException("The factory has the one provider of the test.");

		public void Dispose()
		{
			// The provider belongs to the sinks.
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
