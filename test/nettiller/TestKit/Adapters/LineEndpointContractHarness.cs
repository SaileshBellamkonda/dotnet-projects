// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

#pragma warning disable GBNP0003 // the harness is part of the experimental endpoint test kit

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The shared part of a harness of the endpoint contract whose protocol is a line echo carried on a channel: real runners, as <c>AddNetTiller</c> registers them, with every seam of <see cref="RecordingSinks"/>, one meter factory and
/// leases that can be lost or whose store can be made to fail. A derived class supplies the connection that carries the channel and the device behind it.
/// </summary>
internal abstract class LineEndpointContractHarness : IEndpointContractHarness
{
	private readonly List<ServiceProvider> _providers = [];

	private readonly Meters _meters = new();

	private readonly SwitchableLeaseCoordinator _leases;

	private readonly LineEchoDevice _device;

	private readonly DeviceEndpointDescriptor _descriptor;

	private readonly DeviceEndpointConnect _connect;

	private readonly DeviceCredentials _credentials;

	private readonly Action<INetTillerBuilder> _carrier;

	private readonly Action<IServiceCollection, ILoggerProvider> _logging;

	/// <summary>Builds the runners.</summary>
	/// <param name="device">The device that the server side feeds.</param>
	/// <param name="descriptor">The protocol.</param>
	/// <param name="connect">The connect step.</param>
	/// <param name="credentials">The credentials of a call.</param>
	/// <param name="otherCredentials">Other credentials that sign in as well.</param>
	/// <param name="carrier">Registers the session protocol that carries the channels, and its channel provider.</param>
	/// <param name="logging">Adds logging at every level to the provider of the sinks; the test project has the package for it.</param>
	protected LineEndpointContractHarness(
		LineEchoDevice device,
		DeviceEndpointDescriptor descriptor,
		DeviceEndpointConnect connect,
		DeviceCredentials credentials,
		DeviceCredentials otherCredentials,
		Action<INetTillerBuilder> carrier,
		Action<IServiceCollection, ILoggerProvider> logging)
	{
		_device = device;
		_descriptor = descriptor;
		_connect = connect;
		_credentials = credentials;
		_carrier = carrier;
		_logging = logging;
		_leases = new SwitchableLeaseCoordinator(InProcessLeases());
		OtherCredentials = otherCredentials;
		Sinks = new RecordingSinks(_meters);

		ServiceProvider services = Build();
		Runner = services.GetRequiredService<IDeviceOperationRunner>();
		Health = services.GetRequiredService<NetTillerHealth>();
		FailClosedRunner = Build(static options => options.AuditFailureMode = AuditFailureMode.FailClosed).GetRequiredService<IDeviceOperationRunner>();
		RunnerWithoutApprovalHook = Build(approvalHook: false).GetRequiredService<IDeviceOperationRunner>();
		RunnerWithRedactedOutput = Build(static options => options.RedactCommandOutput = true).GetRequiredService<IDeviceOperationRunner>();
	}

	public EndpointContractCapabilities Capabilities { get; protected init; } = new();

	public IDeviceOperationRunner Runner { get; }

	public IDeviceOperationRunner FailClosedRunner { get; }

	public IDeviceOperationRunner RunnerWithoutApprovalHook { get; }

	public IDeviceOperationRunner RunnerWithRedactedOutput { get; }

	public RecordingSinks Sinks { get; }

	public LoopbackDeviceBase Device => _device;

	// The packages of these three are not references of this project, so a harness that has them overrides.
	public virtual IDeviceOperationRunner? RunnerWithResilience => null;

	public virtual ICommandPolicy? PolicyDenyingWrites => null;

	public virtual IDeviceOperationRunner? RunnerWithDenyLists => null;

	public NetTillerHealth Health { get; }

	public DeviceCredentials OtherCredentials { get; }

	public DeviceOperationSpec ReadSpec { get; } = new() { Name = "echo.get", Access = DeviceOperationAccess.Read, Summary = "echo get /a" };

	public DeviceOperationSpec WriteSpec { get; } = new() { Name = "echo.set", Access = DeviceOperationAccess.Write, Writes = [new() { Kind = WriteKind.Operation, Text = "echo set /a" }] };

	public DeviceOperationSpec ControlSpec { get; } = new() { Name = "echo.restart", Access = DeviceOperationAccess.Control, Writes = [new() { Kind = WriteKind.Operation, Text = "echo restart" }] };

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static (scope, token) => scope.Connection<LineChannelConnection>().SendAsync("get /a", token);

	public Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static (scope, token) => scope.Connection<LineChannelConnection>().SendAsync("set /a", token);

	public DeviceEndpointRequest NewRequest(string host) => new()
	{
		Target = new DeviceTarget(host) { Credentials = _credentials, DeviceKey = host },
		Descriptor = _descriptor,
		Connect = _connect,
	};

	public ValueTask LoseLeasesAsync() => _leases.LoseAllAsync();

	public void FailLeaseStore() => _leases.StoreFails = true;

	public virtual async ValueTask DisposeAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync().ConfigureAwait(false);
		}

		Sinks.Dispose();
		_meters.Dispose();
		GC.SuppressFinalize(this);
	}

	// A runner over the shared device, sinks, meters and leases, with more features registered. The protocol of the endpoint declares the given operations as dangerous.
	protected IDeviceOperationRunner BuildRunner(Action<INetTillerBuilder> extend, IReadOnlyList<string>? dangerous = null) =>
		Build(extend: extend, dangerous: dangerous).GetRequiredService<IDeviceOperationRunner>();

	private static DeviceEndpointDescriptor WithDangerous(DeviceEndpointDescriptor descriptor, IReadOnlyList<string> dangerous) => new()
	{
		Key = descriptor.Key,
		DefaultPort = descriptor.DefaultPort,
		Carrier = descriptor.Carrier,
		CarrierService = descriptor.CarrierService,
		NetworkTransport = descriptor.NetworkTransport,
		RequiresUsername = descriptor.RequiresUsername,
		AcceptedSecrets = descriptor.AcceptedSecrets,
		LeaseGroup = descriptor.LeaseGroup,
		DefaultCapacity = descriptor.DefaultCapacity,
		GuardEveryOperation = descriptor.GuardEveryOperation,
		SupportsDeviceDetection = descriptor.SupportsDeviceDetection,
		PayloadRedaction = descriptor.PayloadRedaction,
		TelemetryName = descriptor.TelemetryName,
		DangerousOperations = dangerous,
	};

	// The in-process coordinator of a container of its own, which all runners of the harness then share.
	private IDeviceLeaseCoordinator InProcessLeases()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic");

		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider.GetRequiredService<IDeviceLeaseCoordinator>();
	}

	// A container of its own over the shared device, sinks, meters and leases.
	private ServiceProvider Build(
		Action<NetTillerOptions>? configure = null, bool approvalHook = true, Action<INetTillerBuilder>? extend = null, IReadOnlyList<string>? dangerous = null)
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

		_logging(services, Sinks.Logging);
		INetTillerBuilder builder = services.AddNetTiller(options =>
		{
			options.DeviceType = "generic";
			options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
			configure?.Invoke(options);
		});
		_ = builder.AddEndpointProtocol("Tests", dangerous is null ? _descriptor : WithDangerous(_descriptor, dangerous));
		_carrier(builder);
		extend?.Invoke(builder);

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
