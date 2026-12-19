// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the rig drives the experimental operation runner

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Real runners, as <c>AddNetTiller</c> registers them, over an in-memory device: every seam of <see cref="RecordingSinks"/> is registered, one meter factory serves them all, and the leases can be lost or their store made to fail.
/// </summary>
internal sealed class OperationRunnerRig : IAsyncDisposable
{
	private readonly List<ServiceProvider> _providers = [];

	private IDeviceOperationRunner? _runner;

	internal OperationRunnerRig()
	{
		Sinks = new RecordingSinks(Meters);
		Leases = new SwitchableLeaseCoordinator(new InProcessDeviceLeaseCoordinator(TimeProvider.System));
		Device = new InMemoryEndpointDevice().Reply(static _ => true, "reply-fake");
	}

	internal TelemetryMeterFactory Meters { get; } = new();

	internal RecordingSinks Sinks { get; }

	internal SwitchableLeaseCoordinator Leases { get; }

	internal InMemoryEndpointDevice Device { get; }

	internal DeviceEndpointDescriptor Descriptor { get; set; } = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token };

	internal IDeviceOperationRunner Runner => _runner ??= Build().GetRequiredService<IDeviceOperationRunner>();

	internal static DeviceOperationSpec Read { get; } = new() { Name = "echo.get", Access = DeviceOperationAccess.Read, Summary = "echo get /a" };

	internal static DeviceOperationSpec Write { get; } = new() { Name = "echo.set", Access = DeviceOperationAccess.Write, Writes = [new() { Kind = WriteKind.Operation, Text = "echo set /a" }] };

	internal static DeviceOperationSpec Control { get; } = new() { Name = "echo.restart", Access = DeviceOperationAccess.Control, Writes = [new() { Kind = WriteKind.Operation, Text = "echo restart" }] };

	internal static Func<DeviceOperationScope, CancellationToken, ValueTask<string>> ReadWork { get; } = static (scope, token) => scope.Connection<InMemoryEndpointConnection>().SendAsync("get /a", token);

	internal static Func<DeviceOperationScope, CancellationToken, ValueTask<string>> WriteWork { get; } = static (scope, token) => scope.Connection<InMemoryEndpointConnection>().SendAsync("set /a", token);

	// A container of its own over the shared device, sinks, meters and leases.
	internal ServiceProvider Build(Action<IServiceCollection>? services = null, Action<NetTillerOptions>? configure = null, bool approvalHook = true, string? serviceKey = null)
	{
		ServiceCollection collection = new();
		_ = collection.AddSingleton<IMeterFactory>(Meters);
		_ = collection.AddSingleton<IDeviceLeaseCoordinator>(Leases);
		_ = collection.AddSingleton(Sinks.Audit);
		_ = collection.AddSingleton(Sinks.Policy);
		_ = collection.AddSingleton(Sinks.WriteGate);
		_ = collection.AddSingleton(Sinks.Guard);
		if (approvalHook)
		{
			_ = collection.AddSingleton(Sinks.Approval);
		}

		_ = collection.AddLogging(logging => logging.AddProvider(Sinks.Logging).SetMinimumLevel(LogLevel.Trace));
		services?.Invoke(collection);
		_ = collection.AddNetTiller(
			options =>
			{
				options.DeviceType = "linux";
				options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
				configure?.Invoke(options);
			},
			serviceKey);

		ServiceProvider provider = collection.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	internal DeviceEndpointRequest NewRequest(string host = "dev-1") => new()
	{
		Target = new DeviceTarget(host) { Credentials = new DeviceCredentials { Token = "token-fake" }, DeviceKey = host },
		Descriptor = Descriptor,
		Connect = Device.ConnectAsync,
	};

	public async ValueTask DisposeAsync()
	{
		foreach (ServiceProvider provider in _providers)
		{
			await provider.DisposeAsync().ConfigureAwait(false);
		}

		Sinks.Dispose();
		Meters.Dispose();
	}
}

/// <summary>
/// An <see cref="IDeviceLeaseCoordinator"/> over another one whose leases a test can lose, and whose store it can make fail: a request that fails open is then still granted, as a shared coordinator grants it.
/// </summary>
/// <param name="inner">The coordinator that counts.</param>
internal sealed class SwitchableLeaseCoordinator(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
{
	private readonly Lock _gate = new();

	private readonly List<CancellationTokenSource> _sources = [];

	private readonly List<DeviceLeaseRequest> _requests = [];

	/// <summary>Gets or sets whether the store fails.</summary>
	public bool StoreFails { get; set; }

	/// <summary>Gets every claim that was asked for.</summary>
	public IReadOnlyList<DeviceLeaseRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			_requests.Add(request);
		}

		if (StoreFails && request.FailurePolicy != DeviceLeaseFailurePolicy.FailOpen)
		{
			throw new DeviceLeaseStoreException("The lease store of the test fails.");
		}

		DeviceLease lease = await inner.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
		CancellationTokenSource source = new();
		lock (_gate)
		{
			_sources.Add(source);
		}

		return new DeviceLease(lease.Key, lease.Slots, lease.FenceToken, lease.DisposeAsync, source.Token);
	}

	/// <summary>Loses every lease that was granted: cancels its lost token.</summary>
	/// <returns>A task that ends when the callbacks of the tokens have run.</returns>
	public async ValueTask LoseAllAsync()
	{
		CancellationTokenSource[] sources;
		lock (_gate)
		{
			sources = [.. _sources];
		}

		foreach (CancellationTokenSource source in sources)
		{
			await source.CancelAsync().ConfigureAwait(false);
		}
	}
}
