// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Contracts;

namespace GoldBull.NetTiller.TestKit.Adapters;

/// <summary>
/// The xunit entry point of <see cref="DeviceCapabilityProviderContractScenarios"/>: derive a test class in the test project of an <see cref="IDeviceCapabilityProvider{T}"/> implementation, supply its
/// harness, and every scenario of the capability provider contract runs against that provider as a test of the same name.
/// </summary>
/// <typeparam name="T">The facility the provider offers.</typeparam>
/// <remarks>
/// The scenarios test the provider side of the seam. A scenario that does not apply to the facility (for example, disposal of a facility that is not <see cref="IAsyncDisposable"/>) is reported as skipped
/// with the reason.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract class DeviceCapabilityProviderContractTests<T>
	where T : class
{
	/// <summary>Creates the harness of the implementation under test for one scenario.</summary>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the harness; it is disposed after the scenario.</returns>
	protected abstract ValueTask<IDeviceCapabilityProviderContractHarness<T>> CreateHarnessAsync();

	/// <summary>TryProvideAsync: a null context is a programming error and fails with ArgumentNullException.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_WithANullContext_ThrowsArgumentNull() => RunAsync(nameof(TryProvide_WithANullContext_ThrowsArgumentNull));

	/// <summary>TryProvideAsync: returns the facility for a lease of the package that owns the provider, and the facility works on that lease.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_ForALeaseItServes_ReturnsAFacilityThatWorks() => RunAsync(nameof(TryProvide_ForALeaseItServes_ReturnsAFacilityThatWorks));

	/// <summary>TryProvideAsync: returns null, not an exception, for a lease it does not apply to (a transport of another package), and does not read or write through that transport.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_ForALeaseItDoesNotServe_ReturnsNull_AndLeavesTheTransportAlone() => RunAsync(nameof(TryProvide_ForALeaseItDoesNotServe_ReturnsNull_AndLeavesTheTransportAlone));

	/// <summary>TryProvideAsync: asking again for the same lease neither fails nor invalidates the facility already handed out.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_Repeated_KeepsEveryFacilityUsable() => RunAsync(nameof(TryProvide_Repeated_KeepsEveryFacilityUsable));

	/// <summary>A provider is a stateless factory shared by all leases and must be safe for concurrent calls.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_Concurrently_NeverFails() => RunAsync(nameof(TryProvide_Concurrently_NeverFails));

	/// <summary>A provider keeps nothing about a lease except through the facility it returns: two leases get two facilities, and ending one does not touch the other.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_ForTwoLeases_GivesIndependentFacilities() => RunAsync(nameof(TryProvide_ForTwoLeases_GivesIndependentFacilities));

	/// <summary>TryProvideAsync observes cancellation: it throws OperationCanceledException or, if it needs no wait, answers as it would without the token; it never hangs or fails otherwise.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_WithACancelledToken_CancelsOrAnswersAsWithoutIt() => RunAsync(nameof(TryProvide_WithACancelledToken_CancelsOrAnswersAsWithoutIt));

	/// <summary>The lease owns what a provider returns: the provider neither closes the connection nor disposes the facility.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task TryProvide_LeavesTheLeaseAndTheFacilityToTheLease() => RunAsync(nameof(TryProvide_LeavesTheLeaseAndTheFacilityToTheLease));

	/// <summary>A facility that implements IAsyncDisposable is disposed by the lease after the connection was closed; disposing it twice is harmless.</summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Facility_DisposedAgainAfterTheLeaseEnded_NeverThrows() => RunAsync(nameof(Facility_DisposedAgainAfterTheLeaseEnded_NeverThrows));

	private async Task RunAsync(string name)
	{
		ContractScenario<IDeviceCapabilityProviderContractHarness<T>> scenario = DeviceCapabilityProviderContractScenarios.Find<T>(name);
		await using IDeviceCapabilityProviderContractHarness<T> harness = await CreateHarnessAsync();

		try
		{
			await scenario.RunAsync(harness, TestContext.Current.CancellationToken);
		}
		catch (ContractNotApplicableException notApplicable)
		{
			Assert.Skip(notApplicable.Message);
		}
	}
}
