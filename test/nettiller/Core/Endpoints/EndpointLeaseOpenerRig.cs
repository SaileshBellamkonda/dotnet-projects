// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the rig drives the experimental endpoint model
#pragma warning disable GBNP0005 // the neutral channel contract

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// An <see cref="EndpointLeaseOpener"/> over the in-process lease coordinator, a fake clock, a carrier transport that records its requests and the loopback echo protocol.
/// </summary>
internal sealed class EndpointLeaseOpenerRig : IAsyncDisposable
{
	private readonly TelemetryMeterFactory _meters = new();

	internal EndpointLeaseOpenerRig()
	{
		Telemetry = new NetTillerTelemetry(_meters, Time);
		Carriers = new CarrierTransportFactory(Echo);
		Sessions = new DeviceSessionFactory([Carriers]);
		Leases = new RecordingLeaseCoordinator(new InProcessDeviceLeaseCoordinator(Time));
		Capabilities.Add<IDeviceChannelProvider>(new DelegateProvider<IDeviceChannelProvider>((context, _) =>
			ValueTask.FromResult<IDeviceChannelProvider?>(context.DeviceTransport is CarrierTransport ? Channels : null)));
	}

	internal ManualTimeProvider Time { get; } = new();

	internal NetTillerTelemetry Telemetry { get; }

	internal NetTillerOptions Options { get; } = new() { DeviceType = "linux", SessionAcquireTimeout = TimeSpan.Zero };

	internal EndpointPoolOptions Pools { get; } = new();

	internal LoopbackEchoEndpoint Echo { get; } = new();

	internal CarrierTransportFactory Carriers { get; }

	/// <summary>Gets or sets the channel provider that the carrier offers, or <see langword="null"/> when no plugin offers one.</summary>
	internal StubChannelProvider? Channels { get; set; } = new();

	internal ListCapabilityRegistry Capabilities { get; } = new();

	internal CapturingLogger Logger { get; } = new();

	internal IDeviceSessionFactory Sessions { get; set; }

	internal IDeviceLeaseCoordinator? Coordinator { get; set; }

	internal RecordingLeaseCoordinator Leases { get; }

	internal TransportDescriptor? Transport { get; set; } = TransportDescriptor.ForSshLike();

	internal IDeviceCredentialProvider? Credentials { get; set; }

	internal SecretDecoders? Decoders { get; set; }

	internal IConnectRetryPolicy Retry { get; set; } = SingleAttemptConnectRetryPolicy.Instance;

	internal List<IConnectionGuard> Guards { get; } = [];

	internal string? ServiceKey { get; set; }

	/// <summary>Gets or sets what remembers the identities that are open. Each rig has its own, so tests do not see each other's hosts.</summary>
	internal EndpointIdentityTracker Identities { get; set; } = new();

	private EndpointLeaseOpener? _opener;

	/// <summary>Gets the opener, made from what the rig holds when it is first used.</summary>
	internal EndpointLeaseOpener Opener => _opener ??= new EndpointLeaseOpener(
		Options,
		Pools,
		AllDrivers.Registry,
		Sessions,
		Coordinator ?? Leases,
		new IdleSessionRegistry(),
		Telemetry,
		Time,
		Retry,
		ServiceKey,
		Transport,
		Credentials,
		Decoders,
		connectionGuards: Guards,
		capabilities: Capabilities,
		logger: Logger,
		identities: Identities);

	internal Task<DeviceEndpointLease> OpenAsync(DeviceEndpointRequest? request = null, CancellationToken? cancellationToken = null) =>
		Opener.OpenAsync(request ?? Echo.Request(), cancellationToken ?? TestContext.Current.CancellationToken);

	public async ValueTask DisposeAsync()
	{
		if (_opener is not null)
		{
			await _opener.DisposeAsync().ConfigureAwait(false);
		}

		_meters.Dispose();
	}
}

/// <summary>
/// The transport factory of the session protocol that carries the channels: it records each request and hands out a transport that records its close.
/// </summary>
internal sealed class CarrierTransportFactory(LoopbackEchoEndpoint endpoint) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private readonly List<DeviceTransportRequest> _requests = [];

	public string Name => TransportDescriptor.ForSshLike().Key;

	internal IReadOnlyList<DeviceTransportRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The connection that the factory hands the transport to disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			_requests.Add(request);
		}

		return ValueTask.FromResult<IDeviceTransport>(new CarrierTransport(endpoint));
	}
}

/// <summary>
/// A connection without a shell.
/// </summary>
internal sealed class CarrierTransport(LoopbackEchoEndpoint endpoint) : IDeviceTransport
{
	public bool IsAlive => !endpoint.CarrierIsDead;

	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public string ReadAvailable() => string.Empty;

	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask DisposeAsync()
	{
		endpoint.NoteClosed("transport");
		return ValueTask.CompletedTask;
	}
}

/// <summary>
/// A channel provider that only stands for one.
/// </summary>
internal sealed class StubChannelProvider : IDeviceChannelProvider
{
	public DeviceChannelCapabilities Capabilities => throw new NotSupportedException();

	public ValueTask<IDeviceChannel> OpenAsync(DeviceChannelRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
