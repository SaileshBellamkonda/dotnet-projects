// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Runs the capability provider scenarios of the package against a provider that is written in this project, so that the package itself shows that the scenarios pass for a provider that keeps the contract and fail, with
/// the clause named, for a provider that breaks it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CapabilityProviderContractRunTests
{
	private const string NULL_CONTEXT = "TryProvide_WithANullContext_ThrowsArgumentNull";
	private const string FOREIGN_LEASE = "TryProvide_ForALeaseItDoesNotServe_ReturnsNull_AndLeavesTheTransportAlone";
	private const string TWO_LEASES = "TryProvide_ForTwoLeases_GivesIndependentFacilities";
	private const string CANCELLED_TOKEN = "TryProvide_WithACancelledToken_CancelsOrAnswersAsWithoutIt";
	private const string DISPOSED_AGAIN = "Facility_DisposedAgainAfterTheLeaseEnded_NeverThrows";
	private const string SERVED_LEASE = "TryProvide_ForALeaseItServes_ReturnsAFacilityThatWorks";

	/// <summary>Gets the names of the scenarios of the set, for the theory that runs every one of them.</summary>
	/// <returns>One row per scenario.</returns>
	public static TheoryData<string> ScenarioNames()
	{
		TheoryData<string> names = [];
		foreach (ContractScenario<IDeviceCapabilityProviderContractHarness<Facility>> scenario in DeviceCapabilityProviderContractScenarios.All<Facility>())
		{
			names.Add(scenario.Name);
		}

		return names;
	}

	/// <summary>
	/// Verifies that every scenario of the set passes for a provider that keeps the contract.
	/// </summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(ScenarioNames))]
	public async Task Scenario_OnAProviderThatKeepsTheContract_Passes(string name)
	{
		// Arrange
		await using Harness harness = new(Fault.None);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, name));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a provider that observes a cancelled token, and says so, passes the cancellation scenario.
	/// </summary>
	[Fact]
	public async Task CancelledTokenScenario_OnAProviderThatObservesCancellation_Passes()
	{
		// Arrange
		await using Harness harness = new(Fault.ObservesCancellation, observesCancellation: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, CANCELLED_TOKEN));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a provider that throws for a lease it does not serve fails the scenario with the type of the exception.
	/// </summary>
	[Fact]
	public async Task ForeignLeaseScenario_OnAProviderThatThrows_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Fault.ThrowsForAForeignLease);

		// Act
		ContractViolationException violation = await Violation(harness, FOREIGN_LEASE);

		// Assert
		Assert.Contains("threw InvalidOperationException", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a provider that reads, writes and probes the transport of a lease it does not serve fails the scenario with the number of calls it made.
	/// </summary>
	[Fact]
	public async Task ForeignLeaseScenario_OnAProviderThatTouchesTheTransport_FailsWithTheNumberOfCalls()
	{
		// Arrange
		await using Harness harness = new(Fault.TouchesAForeignTransport);

		// Act
		ContractViolationException violation = await Violation(harness, FOREIGN_LEASE);

		// Assert
		Assert.Contains("expected 0 but was 4", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a provider that hands the same facility to two leases fails the independence scenario.
	/// </summary>
	[Fact]
	public async Task TwoLeasesScenario_OnAProviderThatSharesTheFacility_Fails()
	{
		// Arrange
		await using Harness harness = new(Fault.SharesOneFacility, sameFacilityPerLease: false);

		// Act
		ContractViolationException violation = await Violation(harness, TWO_LEASES);

		// Assert
		Assert.Contains("Two leases got the same facility", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a provider that throws something other than a cancellation for a cancelled token fails the scenario with the type of the exception.
	/// </summary>
	[Fact]
	public async Task CancelledTokenScenario_OnAProviderThatThrowsAnotherException_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Fault.ThrowsOnACancelledToken);

		// Act
		ContractViolationException violation = await Violation(harness, CANCELLED_TOKEN);

		// Assert
		Assert.Contains("threw InvalidOperationException", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a provider that declares that it observes cancellation, but answers a cancelled token, fails the scenario.
	/// </summary>
	[Fact]
	public async Task CancelledTokenScenario_OnAProviderThatDeclaresMoreThanItDoes_Fails()
	{
		// Arrange
		await using Harness harness = new(Fault.None, observesCancellation: true);

		// Act
		ContractViolationException violation = await Violation(harness, CANCELLED_TOKEN);

		// Assert
		Assert.Contains("declares that it observes cancellation", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lease whose teardown throws does not replace the verdict of a scenario that passed.
	/// </summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData(SERVED_LEASE)]
	[InlineData(DISPOSED_AGAIN)]
	public async Task Scenario_OnALeaseWhoseTeardownThrows_KeepsTheVerdictOfTheScenario(string name)
	{
		// Arrange
		await using Harness harness = new(Fault.None, throwingTeardown: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, name));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a provider that throws for a null context passes the null context scenario, and a provider that does not, fails it.
	/// </summary>
	[Fact]
	public async Task NullContextScenario_OnAProviderThatIgnoresTheArgument_Fails()
	{
		// Arrange
		await using Harness harness = new(Fault.AcceptsANullContext);

		// Act
		ContractViolationException violation = await Violation(harness, NULL_CONTEXT);

		// Assert
		Assert.Contains("TryProvideAsync(null)", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the lookup of a scenario refuses a name that no scenario has and a name that is missing or blank.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrABlankName_Refuses()
	{
		// Arrange / Act
		ArgumentException unknown = Assert.Throws<ArgumentException>(static () => DeviceCapabilityProviderContractScenarios.Find<Facility>("no such scenario"));
		ArgumentException blank = Assert.Throws<ArgumentException>(static () => DeviceCapabilityProviderContractScenarios.Find<Facility>(" "));

		// Assert
		Assert.Equal("name", unknown.ParamName);
		Assert.Contains("no such scenario", unknown.Message, StringComparison.Ordinal);
		Assert.Equal("name", blank.ParamName);
	}

	private static Task Run(Harness harness, string name) => DeviceCapabilityProviderContractScenarios.Find<Facility>(name).RunAsync(harness, TestContext.Current.CancellationToken);

	private static async Task<ContractViolationException> Violation(Harness harness, string name) => await Assert.ThrowsAsync<ContractViolationException>(() => Run(harness, name));

	// The faults that a provider of the tests can have; each breaks one clause.
	private enum Fault
	{
		None,
		ThrowsForAForeignLease,
		TouchesAForeignTransport,
		SharesOneFacility,
		ThrowsOnACancelledToken,
		ObservesCancellation,
		AcceptsANullContext,
	}

	// The facility of the provider: it works until it is disposed, and disposing it again is harmless.
	private sealed class Facility : IAsyncDisposable
	{
		private bool _disposed;

		internal void Ping() => ObjectDisposedException.ThrowIf(_disposed, this);

		public ValueTask DisposeAsync()
		{
			_disposed = true;
			return ValueTask.CompletedTask;
		}
	}

	// A provider of facilities that serves the leases of the SSH-like protocol with one facility per lease and declines every other protocol.
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The shared facility holds no resource: disposing it only sets a flag, and the scenarios dispose it through the lease.")]
	private sealed class FacilityProvider(Fault fault) : IDeviceCapabilityProvider<Facility>
	{
		private readonly ConcurrentDictionary<DeviceCapabilityContext, Facility> _byLease = new(ReferenceEqualityComparer.Instance);
		private readonly Facility _shared = new();

		public async ValueTask<Facility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
		{
			if (fault != Fault.AcceptsANullContext)
			{
				ArgumentNullException.ThrowIfNull(context);
			}
			else if (context is null)
			{
				return null;
			}

			if (!string.Equals(context.Transport.Key, "ssh", StringComparison.Ordinal))
			{
				return await Decline(context, cancellationToken);
			}

			if (cancellationToken.IsCancellationRequested)
			{
				switch (fault)
				{
					case Fault.ObservesCancellation:
						cancellationToken.ThrowIfCancellationRequested();
						break;
					case Fault.ThrowsOnACancelledToken:
						throw new InvalidOperationException("The token was cancelled.");
					default:
						break;
				}
			}

			return fault == Fault.SharesOneFacility ? _shared : _byLease.GetOrAdd(context, static _ => new Facility());
		}

		private async ValueTask<Facility?> Decline(DeviceCapabilityContext context, CancellationToken cancellationToken)
		{
			switch (fault)
			{
				case Fault.ThrowsForAForeignLease:
					throw new InvalidOperationException("Not a lease of mine.");
				case Fault.TouchesAForeignTransport:
					IDeviceTransport transport = context.DeviceTransport;
					_ = transport.IsAlive;
					await transport.WriteAsync("probe", cancellationToken);
					_ = transport.ReadAvailable();
					_ = await transport.WaitForDataAsync(TimeSpan.Zero, cancellationToken);
					return null;
				default:
					return null;
			}
		}
	}

	// A lease over a transport double: ending it closes the transport, and its teardown can be made to throw.
	private sealed class Lease(TransportDouble transport, bool throwingTeardown) : IDeviceCapabilityContractLease<Facility>
	{
		public DeviceCapabilityContext Context { get; } = new ContractCapabilityContext(transport);

		public bool IsAlive => transport.Alive;

		public ValueTask ProbeAsync(Facility facility, CancellationToken cancellationToken)
		{
			facility.Ping();
			return ValueTask.CompletedTask;
		}

		public ValueTask EndAsync(CancellationToken cancellationToken)
		{
			transport.Alive = false;
			return ValueTask.CompletedTask;
		}

		public async ValueTask DisposeAsync()
		{
			await transport.DisposeAsync();
			if (throwingTeardown)
			{
				throw new InvalidOperationException("The teardown failed.");
			}
		}
	}

	private sealed class Harness(Fault fault, bool observesCancellation = false, bool sameFacilityPerLease = true, bool throwingTeardown = false) : IDeviceCapabilityProviderContractHarness<Facility>
	{
		public DeviceCapabilityProviderContractCapabilities Capabilities { get; } = new() { ObservesCancellation = observesCancellation, ReturnsTheSameFacilityPerLease = sameFacilityPerLease };

		public IDeviceCapabilityProvider<Facility> Provider { get; } = new FacilityProvider(fault);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The lease owns the transport and disposes it.")]
		public ValueTask<IDeviceCapabilityContractLease<Facility>> OpenLeaseAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceCapabilityContractLease<Facility>>(new Lease(new TransportDouble(), throwingTeardown));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
