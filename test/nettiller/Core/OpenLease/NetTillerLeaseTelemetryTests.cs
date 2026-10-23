// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the instruments and the log entries of the session lease and of its capability providers: the catalogue names them, the client records them, and they carry the device type and the type name of a
/// failure, nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases are disposed by the tests; the rig disposes the client.")]
public sealed class NetTillerLeaseTelemetryTests
{
	private const string SECRET_TEXT = "password=hunter2";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static double[] Values(ClientRig rig, string metric) => [.. rig.Observation.Of(metric).Select(static measurement => measurement.Value)];

	/// <summary>A filter that runs the operation twice and returns the second result.</summary>
	private sealed class RunTwiceFilter : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			_ = await continuation(cancellationToken).ConfigureAwait(false);
			return await continuation(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>A facility whose disposal fails with text that must not be logged.</summary>
	private sealed class FailingFacility : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => throw new InvalidOperationException(SECRET_TEXT);
	}

	#region The catalogue

	/// <summary>
	/// Verifies the names, kinds, units and tags of the three instruments: they are pinned, because dashboards read them.
	/// </summary>
	[Fact]
	public void TheCatalogue_NamesTheLeaseInstruments_WithTheDeviceTypeAsTheOnlyTag()
	{
		// Act
		NetTillerInstrumentInfo held = Assert.Single(NetTillerTelemetryCatalog.Instruments, static info => info.Name == "nettiller.lease.held");
		NetTillerInstrumentInfo lost = Assert.Single(NetTillerTelemetryCatalog.Instruments, static info => info.Name == "nettiller.lease.lost");
		NetTillerInstrumentInfo failures = Assert.Single(NetTillerTelemetryCatalog.Instruments, static info => info.Name == "nettiller.capability.failures");

		// Assert
		Assert.Equal((NetTillerInstrumentKind.UpDownCounter, "{lease}"), (held.Kind, held.Unit));
		Assert.Equal((NetTillerInstrumentKind.Counter, "{lease}"), (lost.Kind, lost.Unit));
		Assert.Equal((NetTillerInstrumentKind.Counter, "{failure}"), (failures.Kind, failures.Unit));
		Assert.All([held, lost, failures], static info => Assert.Equal([NetTillerTelemetryNames.TAG_DEVICE_TYPE], info.TagKeys));
		Assert.Equal(NetTillerTelemetryNames.METRIC_LEASE_HELD, held.Name);
		Assert.Equal(NetTillerTelemetryNames.METRIC_LEASE_LOST, lost.Name);
		Assert.Equal(NetTillerTelemetryNames.METRIC_CAPABILITY_FAILURES, failures.Name);
	}

	/// <summary>
	/// Verifies that the log entries of the lease are in the blocks the registry names for them, with the ids that are pinned.
	/// </summary>
	[Fact]
	public void TheLogRegistry_NamesTheLeaseEvents_InTheirBlocks()
	{
		// Assert
		Assert.Equal(6100, NetTillerLogEvents.Lease.LEASE_LOST);
		Assert.Equal(10000, NetTillerLogEvents.Features.CAPABILITY_PROVIDER_FAILED);
		Assert.Equal(10001, NetTillerLogEvents.Features.FACILITY_DISPOSE_FAILED);
		Assert.Contains(NetTillerLogEvents.Ranges, static range => range is { First: 6000, Last: 6999, Owner: LogEventOwner.Core });
		Assert.Contains(NetTillerLogEvents.Ranges, static range => range is { First: 10000, Last: 10999, Owner: LogEventOwner.Core });
	}

	#endregion

	#region Leases held

	/// <summary>
	/// Verifies that a lease counts as held from the open until it is disposed, and that a second disposal does not count again.
	/// </summary>
	[Fact]
	public async Task LeaseHeld_GoesUpWithTheOpen_AndDownOnceWithTheDisposal()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		double[] whileOpen = Values(rig, NetTillerTelemetryNames.METRIC_LEASE_HELD);
		await lease.DisposeAsync();
		await lease.DisposeAsync();

		// Assert
		Assert.Equal([1d], whileOpen);
		Assert.Equal([1d, -1d], Values(rig, NetTillerTelemetryNames.METRIC_LEASE_HELD));
		Assert.All(rig.Observation.Of(NetTillerTelemetryNames.METRIC_LEASE_HELD), static measurement => Assert.Equal("linux", measurement.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]));
	}

	/// <summary>
	/// Verifies that an open that fails holds no lease and counts none.
	/// </summary>
	[Fact]
	public async Task LeaseHeld_WhenTheOpenFails_IsNeverCounted()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.FailNext(new DeviceConnectionException("The device refused the connection."));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.OpenAsync(Target, cancellationToken: Ct));

		// Assert
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_LEASE_HELD));
	}

	/// <summary>
	/// Verifies that the leases a filter made and did not return are counted and released like the one it returned, so the count comes back to zero.
	/// </summary>
	[Fact]
	public async Task LeaseHeld_WhenAFilterRunsTheOpenTwice_CountsEveryLeaseAndReleasesTheSurplus()
	{
		// Arrange
		using ClientRig rig = new(o => o.MaxConcurrentSessionsPerDevice = 2, filters: [new RunTwiceFilter()]);

		// Act
		DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		double heldWhileOpen = Values(rig, NetTillerTelemetryNames.METRIC_LEASE_HELD).Sum();
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(1d, heldWhileOpen);
		Assert.Equal(0d, Values(rig, NetTillerTelemetryNames.METRIC_LEASE_HELD).Sum());
	}

	#endregion

	#region Leases lost

	/// <summary>
	/// Verifies that a lost lease is counted once, with the device type and nothing else, and logged once at Warning without a host.
	/// </summary>
	[Fact]
	public async Task LeaseLost_IsCountedAndLoggedOnce()
	{
		// Arrange
		CapturingLogger logger = new();
		InProcessDeviceLeaseCoordinator inner = new(TimeProvider.System);
		LosableLeaseCoordinator coordinator = new(inner);
		using ClientRig rig = new(leases: coordinator, logger: logger);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(new DeviceTarget("rack7-leaf3.example.test"), cancellationToken: Ct);

		// Act
		coordinator.Lose();
		coordinator.Lose();

		// Assert
		ObservedMeasurement lost = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_LEASE_LOST));
		Assert.Equal(1d, lost.Value);
		KeyValuePair<string, object?> tag = Assert.Single(lost.Tags);
		Assert.Equal((NetTillerTelemetryNames.TAG_DEVICE_TYPE, "linux"), (tag.Key, tag.Value));
		CapturedLog entry = Assert.Single(logger.Entries, static log => log.EventId.Id == 6100);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Equal("DeviceLeaseLost", entry.EventId.Name);
		Assert.Contains("DeviceType=linux", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(logger.Entries.Where(static log => log.Level >= LogLevel.Information), static log => log.Message.Contains("rack7", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a lease that is not lost leaves the counter and the log alone.
	/// </summary>
	[Fact]
	public async Task LeaseLost_ForALeaseThatIsKept_RecordsNothing()
	{
		// Arrange
		CapturingLogger logger = new();
		using ClientRig rig = new(logger: logger);

		// Act
		DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		await lease.DisposeAsync();

		// Assert
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_LEASE_LOST));
		Assert.DoesNotContain(logger.Entries, static log => log.EventId.Id == 6100);
	}

	#endregion

	#region Capability providers

	/// <summary>
	/// Verifies that a failing provider is counted with the device type, logged at Warning with the type name of the failure, and that nothing the provider wrote reaches the log.
	/// </summary>
	[Fact]
	public async Task CapabilityFailure_IsCountedAndLogged_WithoutWhatTheProviderWrote()
	{
		// Arrange
		CapturingLogger logger = new();
		ListCapabilityRegistry registry = new();
		_ = registry.Add<LeasedFacility>(new DelegateProvider<LeasedFacility>(static (_, _) => throw new InvalidOperationException(SECRET_TEXT)));
		using ClientRig rig = new(capabilities: registry, logger: logger);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		_ = await Assert.ThrowsAsync<NetTillerException>(async () => await lease.GetCapabilityAsync<LeasedFacility>(Ct));

		// Assert
		ObservedMeasurement failure = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CAPABILITY_FAILURES));
		Assert.Equal("linux", failure.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]);
		Assert.Single(failure.Tags);
		CapturedLog entry = Assert.Single(logger.Entries, static log => log.EventId.Id == 10000);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("ExceptionType=InvalidOperationException", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a provider that answers, or declines, is neither counted nor logged as a failure.
	/// </summary>
	[Fact]
	public async Task CapabilityFailure_ForProvidersThatAnswerOrDecline_RecordsNothing()
	{
		// Arrange
		CapturingLogger logger = new();
		ListCapabilityRegistry registry = new();
		EventLog events = new();
		_ = registry.Add<LeasedFacility>(new DelegateProvider<LeasedFacility>((_, _) => ValueTask.FromResult<LeasedFacility?>(new LeasedFacility(events))));
		using ClientRig rig = new(capabilities: registry, logger: logger, eventLog: events);
		await using DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);

		// Act
		_ = await lease.GetCapabilityAsync<LeasedFacility>(Ct);
		_ = await lease.GetCapabilityAsync<OtherFacility>(Ct);

		// Assert
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CAPABILITY_FAILURES));
		Assert.DoesNotContain(logger.Entries, static log => log.EventId.Id is 10000 or 10001);
	}

	/// <summary>
	/// Verifies that a facility that fails to dispose is logged at Warning with the type name of the failure only, that the lease still ends, and that the slot is released.
	/// </summary>
	[Fact]
	public async Task FacilityDisposeFailure_IsLogged_AndTheSlotIsReleased()
	{
		// Arrange
		CapturingLogger logger = new();
		ListCapabilityRegistry registry = new();
		_ = registry.Add<FailingFacility>(new DelegateProvider<FailingFacility>(static (_, _) => ValueTask.FromResult<FailingFacility?>(new FailingFacility())));
		using ClientRig rig = new(capabilities: registry, logger: logger);
		DeviceSessionLease lease = await rig.Client.OpenAsync(Target, cancellationToken: Ct);
		_ = await lease.GetCapabilityAsync<FailingFacility>(Ct);

		// Act
		await lease.DisposeAsync();

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries, static log => log.EventId.Id == 10001);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("ExceptionType=InvalidOperationException", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", logger.AllText, StringComparison.Ordinal);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CAPABILITY_FAILURES));
	}

	#endregion
}
