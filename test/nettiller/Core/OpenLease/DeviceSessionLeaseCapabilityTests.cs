// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the facilities of a lease: they come from the providers the plugins registered, the lease owns them, and the end of the lease disposes them between the close of the connection and the release of the slot.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases are disposed by the tests; the rig disposes the client.")]
public sealed class DeviceSessionLeaseCapabilityTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <summary>
	/// Verifies that a lease asks the providers of the client for a facility and returns the same instance every time.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_ReturnsTheFacilityOfTheRegisteredProvider_Once()
	{
		// Arrange
		EventLog events = new();
		ListCapabilityRegistry registry = new();
		DelegateProvider<LeasedFacility> provider = new((_, _) => ValueTask.FromResult<LeasedFacility?>(new LeasedFacility(events)));
		_ = registry.Add<LeasedFacility>(provider);
		using ClientRig rig = new(capabilities: registry, eventLog: events);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		LeasedFacility? first = await lease.GetCapabilityAsync<LeasedFacility>(Ct);
		LeasedFacility? second = await lease.GetCapabilityAsync<LeasedFacility>(Ct);

		// Assert
		Assert.NotNull(first);
		Assert.Same(first, second);
		Assert.Equal(1, provider.Calls);
	}

	/// <summary>
	/// Verifies that the provider is told the device type, the protocol of the connection and the transport of the leased session.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_GivesTheProviderTheFactsOfTheLeasedSession()
	{
		// Arrange
		EventLog events = new();
		ListCapabilityRegistry registry = new();
		string? deviceType = null;
		string? protocol = null;
		IDeviceTransport? transport = null;
		_ = registry.Add<LeasedFacility>(new DelegateProvider<LeasedFacility>((context, _) =>
		{
			deviceType = context.DeviceType;
			protocol = context.Transport.Key;
			transport = context.DeviceTransport;
			return ValueTask.FromResult<LeasedFacility?>(new LeasedFacility(events));
		}));
		using ClientRig rig = new(capabilities: registry, eventLog: events);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		_ = await lease.GetCapabilityAsync<LeasedFacility>(Ct);

		// Assert
		Assert.Equal("linux", deviceType);
		Assert.Equal("ssh", protocol);
		Assert.NotNull(transport);
	}

	/// <summary>
	/// Verifies that a lease of a client that redacts command output gives no facility and asks no provider, because a facility can hand out device text as printed.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_OnALeaseThatRedactsItsOutput_GivesNothingAndAsksNoProvider()
	{
		// Arrange
		EventLog events = new();
		ListCapabilityRegistry registry = new();
		DelegateProvider<LeasedFacility> provider = new((_, _) => ValueTask.FromResult<LeasedFacility?>(new LeasedFacility(events)));
		_ = registry.Add<LeasedFacility>(provider);
		using ClientRig rig = new(static options => options.RedactCommandOutput = true, capabilities: registry, eventLog: events);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		DeviceUnsupportedException refused = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await lease.GetCapabilityAsync<LeasedFacility>(Ct));

		// Assert
		Assert.Equal("The facilities of a leased session are not available while the output is redacted (NetTillerOptions.RedactCommandOutput): a facility can hand out device text as the device printed it.", refused.Message);
		Assert.Equal(0, provider.Calls);
	}

	/// <summary>
	/// Verifies that a facility nobody provides is null for the lease, which is how a caller finds out that a plugin is not installed.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_WithoutAProvider_ReturnsNull()
	{
		// Arrange
		using ClientRig rig = new();
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		LeasedFacility? facility = await lease.GetCapabilityAsync<LeasedFacility>(Ct);

		// Assert
		Assert.Null(facility);
	}

	/// <summary>
	/// Verifies that two leases get a facility each, and that a provider failure reaches the caller with fixed text and without the text of the provider.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_WhenTheProviderThrows_ThrowsFixedText()
	{
		// Arrange
		ListCapabilityRegistry registry = new();
		_ = registry.Add<LeasedFacility>(new DelegateProvider<LeasedFacility>(static (_, _) => throw new InvalidOperationException("password=hunter2")));
		using ClientRig rig = new(capabilities: registry);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		NetTillerException failure = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetCapabilityAsync<LeasedFacility>(Ct));

		// Assert
		Assert.Equal("A capability provider failed while it was asked for a facility of the device lease.", failure.Message);
		Assert.DoesNotContain("hunter2", failure.ToString(), StringComparison.Ordinal);
		Assert.True(lease.Session.IsAlive);
	}

	/// <summary>
	/// Verifies the order of the end of a lease that owns a facility: the connection closes, then the facility is disposed, then the slot is released.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesTheFacilitiesBetweenTheCloseOfTheConnectionAndTheReleaseOfTheSlot()
	{
		// Arrange
		EventLog events = new();
		ListCapabilityRegistry registry = new();
		_ = registry.Add<LeasedFacility>(new DelegateProvider<LeasedFacility>((_, _) => ValueTask.FromResult<LeasedFacility?>(new LeasedFacility(events))));
		using ClientRig rig = new(capabilities: registry, eventLog: events);
		DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		_ = await lease.GetCapabilityAsync<LeasedFacility>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(["lease:acquire", "transport:create", "transport:dispose", "facility:dispose", "lease:release"], events.Events);
	}

	/// <summary>
	/// Verifies that a facility that fails to dispose does not keep the slot: the slot is released and the end of the lease does not throw.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenAFacilityFailsToDispose_StillReleasesTheSlot()
	{
		// Arrange
		ListCapabilityRegistry registry = new();
		_ = registry.Add<FailingFacility>(new DelegateProvider<FailingFacility>(static (_, _) => ValueTask.FromResult<FailingFacility?>(new FailingFacility())));
		using ClientRig rig = new(capabilities: registry);
		DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		_ = await lease.GetCapabilityAsync<FailingFacility>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that the facilities of a lease are its own: a second lease asks the providers again.
	/// </summary>
	[Fact]
	public async Task GetCapabilityAsync_ForTwoLeases_AsksTheProvidersForEach()
	{
		// Arrange
		EventLog events = new();
		ListCapabilityRegistry registry = new();
		DelegateProvider<LeasedFacility> provider = new((_, _) => ValueTask.FromResult<LeasedFacility?>(new LeasedFacility(events)));
		_ = registry.Add<LeasedFacility>(provider);
		using ClientRig rig = new(o => o.MaxConcurrentSessionsPerDevice = 2, capabilities: registry, eventLog: events);
		await using DeviceSessionLease first = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		await using DeviceSessionLease second = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		LeasedFacility? one = await first.GetCapabilityAsync<LeasedFacility>(Ct);
		LeasedFacility? two = await second.GetCapabilityAsync<LeasedFacility>(Ct);

		// Assert
		Assert.NotSame(one, two);
		Assert.Equal(2, provider.Calls);
	}

	private sealed class FailingFacility : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => throw new InvalidOperationException("dispose failed");
	}
}
