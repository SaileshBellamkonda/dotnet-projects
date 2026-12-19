// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint lease

using System.Reflection;

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Sessions;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="DeviceEndpointLease"/>: what it exposes, how it ends, what a lost lease does, what a capability provider sees through it, and the interface that it shares with the command-line lease.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease under test owns what the helpers create, and the tests dispose it.")]
public sealed class DeviceEndpointLeaseTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static readonly ResolvedEndpoint _endpoint = new("echo", "h.example.com", 7, "h.example.com:7", "h.example.com:7#echo", "linux", null, null);

	private readonly ListCapabilityRegistry _registry = new();

	private readonly List<string> _order = [];

	private int _releases;

	private int _abandoned;

	private static DeviceEndpointDescriptor Descriptor() => new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, TelemetryName = "loopback" };

	private DeviceEndpointLease Lease(
		IAsyncDisposable? connection = null,
		IDeviceTransport? transport = null,
		Action? onLost = null,
		CancellationTokenSource? lost = null,
		Func<ValueTask>? release = null,
		TimeSpan? closeLimit = null,
		ILogger? logger = null,
		TimeProvider? timeProvider = null)
	{
		BoundedCloser closer = new(closeLimit ?? TimeSpan.FromSeconds(30), null, null, _endpoint.Host, _endpoint.Port, _endpoint.DeviceType, _ => Interlocked.Increment(ref _abandoned));
		LeaseCapabilities capabilities = new(_registry, _endpoint.DeviceType, Descriptor().ToTransportDescriptor(), transport ?? InertDeviceTransport.Instance, closer, null, _endpoint, logger, timeProvider);
		return new DeviceEndpointLease(
			_endpoint,
			new DeviceEndpointInfo { ServerIdentity = "echo/1" },
			connection ?? new Tracked(_order, "connection"),
			fenceToken: 42,
			capabilities,
			closer,
			release ?? (() =>
			{
				_releases++;
				_order.Add("release");
				return ValueTask.CompletedTask;
			}),
			onLost,
			lostToken: lost?.Token ?? CancellationToken.None);
	}

	/// <summary>
	/// Verifies what the lease says about itself, and that the connection is handed out as its own type.
	/// </summary>
	[Fact]
	public async Task Lease_ExposesTheEndpointTheTokenAndTheConnection()
	{
		// Arrange
		Tracked connection = new(_order, "connection");
		using CancellationTokenSource lost = new();
		await using DeviceEndpointLease lease = Lease(connection, lost: lost);

		// Act and Assert
		Assert.Same(_endpoint, lease.Endpoint);
		Assert.Equal("echo/1", lease.Info.ServerIdentity);
		Assert.Equal("h.example.com:7", lease.Identity);
		Assert.Equal(42, lease.FenceToken);
		Assert.Equal(lost.Token, lease.LostToken);
		Assert.Same(connection, lease.Connection<Tracked>());
		InvalidOperationException wrong = Assert.Throws<InvalidOperationException>(() => lease.Connection<string>());
		Assert.Equal(DeviceEndpointLease.WRONG_CONNECTION_MESSAGE, wrong.Message);
	}

	/// <summary>
	/// Verifies that disposal closes the facilities, then the connection, then gives the slot back, once, and that the lease cannot be used afterwards.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_ClosesEverythingAndReleasesTheSlotOnce()
	{
		// Arrange
		_ = _registry.Add(new DelegateProvider<Tracked>((_, _) => ValueTask.FromResult<Tracked?>(new Tracked(_order, "facility"))));
		DeviceEndpointLease lease = Lease();
		_ = await lease.GetCapabilityAsync<Tracked>(Ct);

		// Act
		await lease.DisposeAsync();
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["facility", "connection", "release"], _order);
		_ = Assert.Throws<ObjectDisposedException>(() => lease.Connection<Tracked>());
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(async () => await lease.GetCapabilityAsync<Tracked>(Ct));
	}

	/// <summary>
	/// Verifies that disposal does not throw when the connection or the release does, and that the slot is given back after a connection that fails to close.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheConnectionAndTheReleaseThrow_DoesNotThrow()
	{
		// Arrange
		int released = 0;
		DeviceEndpointLease lease = Lease(new Failing(), release: () =>
		{
			released++;
			throw new InvalidOperationException("release-fake");
		});

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(1, released);
	}

	/// <summary>
	/// Verifies that a close that does not end is abandoned after the limit, reported, and does not keep the slot.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCloseHangs_AbandonsItAndReleasesTheSlot()
	{
		// Arrange
		DeviceEndpointLease lease = Lease(new Hanging(), closeLimit: TimeSpan.FromMilliseconds(50));

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(1, _abandoned);
		Assert.Equal(1, _releases);
	}

	/// <summary>
	/// Verifies that a lost lease closes its connection, tells its owner once, refuses to hand out anything, and still gives the slot back when it is disposed.
	/// </summary>
	[Fact]
	public async Task LostLease_ClosesTheConnectionAndRefusesUse()
	{
		// Arrange
		int told = 0;
		using CancellationTokenSource lost = new();
		DeviceEndpointLease lease = Lease(onLost: () => told++, lost: lost);

		// Act
		await lost.CancelAsync();

		// Assert
		DeviceConnectionException failure = Assert.Throws<DeviceConnectionException>(() => lease.Connection<Tracked>());
		Assert.Equal(DeviceSessionLease.LOST_MESSAGE, failure.Message);
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await lease.GetCapabilityAsync<Tracked>(Ct));
		await lease.DisposeAsync();
		Assert.Equal(1, told);
		Assert.Equal(["connection", "release"], _order);
	}

	/// <summary>
	/// Verifies that a lease whose owner asked not to be told still closes its connection when it is lost.
	/// </summary>
	[Fact]
	public async Task LostLease_WithoutAnOwnerToTell_ClosesTheConnection()
	{
		// Arrange
		using CancellationTokenSource lost = new();
		await using DeviceEndpointLease lease = Lease(lost: lost);

		// Act
		await lost.CancelAsync();
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["connection", "release"], _order);
	}

	/// <summary>
	/// Verifies that a server that does not name itself has no identity, and that nothing counts as cut.
	/// </summary>
	[Fact]
	public void Info_WithANullServerIdentity_HasNone()
	{
		// Act
		DeviceEndpointInfo info = new() { ServerIdentity = null };

		// Assert
		Assert.Null(info.ServerIdentity);
		Assert.False(info.Truncated);
	}

	/// <summary>
	/// Verifies that a provider sees the endpoint, the logger, the clock and a transport description made from the descriptor, and that one that needs a real transport gives nothing for the inert one.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_GivesTheProviderTheEndpointContext()
	{
		// Arrange
		ILogger logger = NullLoggerFactory.Instance.CreateLogger("endpoint-test");
		TimeProvider clock = new FixedClock();
		DeviceCapabilityContext? seen = null;
		_ = _registry.Add(new DelegateProvider<object>((context, _) =>
		{
			seen = context;
			return ValueTask.FromResult<object?>(null);
		}));
		_ = _registry.Add(new DelegateProvider<Tracked>((context, _) => ValueTask.FromResult<Tracked?>(context.DeviceTransport.IsAlive ? new Tracked(_order, "facility") : null)));
		await using DeviceEndpointLease lease = Lease(logger: logger, timeProvider: clock);

		// Act
		object? nothing = await lease.GetCapabilityAsync<object>(Ct);
		Tracked? refused = await lease.GetCapabilityAsync<Tracked>(Ct);

		// Assert
		Assert.Null(nothing);
		Assert.Null(refused);
		Assert.NotNull(seen);
		Assert.Same(_endpoint, seen.Endpoint);
		Assert.Same(logger, seen.Logger);
		Assert.Same(clock, seen.TimeProvider);
		Assert.Equal("linux", seen.DeviceType);
		Assert.Equal("echo", seen.Transport.Key);
		Assert.Equal(7, seen.Transport.DefaultPort);
		Assert.Equal(TransportSecretKinds.Token, seen.Transport.AcceptedSecrets);
		Assert.Equal("loopback", seen.Transport.TelemetryName);
		Assert.False(seen.Transport.SupportsFileChannel);
	}

	/// <summary>
	/// Verifies that a context that overrides only what it had to has no endpoint, logs nothing and uses the system clock.
	/// </summary>
	[Fact]
	public async Task Context_WithoutAnEndpoint_HasTheDefaults()
	{
		// Arrange
		DeviceCapabilityContext? seen = null;
		_ = _registry.Add(new DelegateProvider<object>((context, _) =>
		{
			seen = context;
			return ValueTask.FromResult<object?>(null);
		}));
		await using LeaseCapabilities capabilities = new(_registry, "linux", TransportDescriptor.ForSshLike(), new IdleTransport(), new BoundedCloser(TimeSpan.FromSeconds(30), null, null, "h", 22, "linux"));

		// Act
		_ = await capabilities.GetAsync<object>(Ct);

		// Assert
		Assert.NotNull(seen);
		Assert.Null(seen.Endpoint);
		Assert.Same(NullLogger.Instance, seen.Logger);
		Assert.Same(TimeProvider.System, seen.TimeProvider);
	}

	/// <summary>
	/// Verifies that both leases are lease handles, and that the session of the command-line lease stays non-nullable.
	/// </summary>
	[Fact]
	public void BothLeases_AreLeaseHandles_AndTheSessionStaysNonNullable()
	{
		// Act
		NullabilityInfo session = new NullabilityInfoContext().Create(typeof(DeviceSessionLease).GetProperty(nameof(DeviceSessionLease.Session))!);

		// Assert
		Assert.True(typeof(IDeviceLeaseHandle).IsAssignableFrom(typeof(DeviceSessionLease)));
		Assert.True(typeof(IDeviceLeaseHandle).IsAssignableFrom(typeof(DeviceEndpointLease)));
		Assert.Equal(NullabilityState.NotNull, session.ReadState);
		Assert.Equal("GBNP0003", typeof(DeviceEndpointLease).GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId);
		Assert.Null(typeof(IDeviceLeaseHandle).GetCustomAttribute<ExperimentalAttribute>());
	}

	/// <summary>
	/// Verifies that what a connection step reports is bounded and copied.
	/// </summary>
	[Fact]
	public void Info_CutsWhatIsTooLarge_AndSaysSo()
	{
		// Arrange
		List<string> capabilities = [.. Enumerable.Range(0, 600).Select(static index => new string('c', 300) + index)];
		Dictionary<string, string> attributes = Enumerable.Range(0, 100).ToDictionary(static index => $"k{index:000}" + new string('k', 100), static _ => new string('v', 600), StringComparer.Ordinal);

		// Act
		DeviceEndpointInfo large = new() { ServerIdentity = new string('s', 600), Capabilities = capabilities, Attributes = attributes };
		DeviceEndpointInfo small = new() { ServerIdentity = "echo/1", Capabilities = ["one"], Attributes = new Dictionary<string, string> { ["name"] = "value" } };

		// Assert
		Assert.Equal(512, large.ServerIdentity!.Length);
		Assert.Equal(512, large.Capabilities.Count);
		Assert.All(large.Capabilities, static entry => Assert.Equal(256, entry.Length));
		Assert.Equal(64, large.Attributes.Count);
		Assert.All(large.Attributes, static entry => Assert.Equal((64, 512), (entry.Key.Length, entry.Value.Length)));
		Assert.True(large.Truncated);
		Assert.False(small.Truncated);
		Assert.Equal(["one"], small.Capabilities);
		Assert.Equal("value", small.Attributes["name"]);
		Assert.False(new DeviceEndpointInfo().Truncated);
		Assert.Empty(new DeviceEndpointInfo().Capabilities);
		Assert.Empty(new DeviceEndpointInfo().Attributes);
	}

	private sealed class Tracked(List<string> order, string name) : IAsyncDisposable
	{
		public ValueTask DisposeAsync()
		{
			order.Add(name);
			return ValueTask.CompletedTask;
		}
	}

	private sealed class Failing : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => throw new InvalidOperationException("close-fake");
	}

	private sealed class Hanging : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => new(new TaskCompletionSource().Task);
	}

	private sealed class FixedClock : TimeProvider;
}
