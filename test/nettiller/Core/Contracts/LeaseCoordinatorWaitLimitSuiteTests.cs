// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Connections;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the part of the lease coordinator contract suite that is about the wait limit of a request: a coordinator that gives up on a finite wait at once, as if the limit were zero, fails the three scenarios that let a wait
/// limit run out, on the real clock of a coordinator over a store as well as on a fake clock, so the clause "not before the limit" is checked and not only that the wait ends.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseCoordinatorWaitLimitSuiteTests
{
	private const string TIMEOUT = "Acquire_WhenNoSlotFreesUpInTime_ThrowsDeviceBusyException";

	private const string WAITER = "Acquire_WhenAWaiterTimesOut_LeavesTheHoldersSlotHeld";

	private const string PAIR = "Acquire_WithTwoSlotsWhenTheSecondSlotDoesNotFreeUpInTime_ThrowsBusyAndHoldsNothing";

	/// <summary>Gets the scenarios that let the wait limit of a request run out.</summary>
	/// <value>The names of the scenarios.</value>
	public static TheoryData<string> WaitLimitScenarios => [TIMEOUT, WAITER, PAIR];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static LeaseCoordinatorContractHarness GivesUpEarly(bool realTime)
	{
		TimeProvider clock = realTime ? TimeProvider.System : new ManualTimeProvider();
		return new LeaseCoordinatorContractHarness(new GivesUpEarlyCoordinator(new InProcessDeviceLeaseCoordinator(clock)), clock, LeaseCoordinatorContractHarness.InProcessCapabilities(realTime));
	}

	/// <summary>
	/// Verifies that a coordinator which ends every finite wait at once fails each scenario about the wait limit on the real clock, with the scenario name first and the early end named, so a coordinator over a store that ignores the
	/// wait limit is found.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(WaitLimitScenarios))]
	public async Task Scenario_OnACoordinatorThatGivesUpEarly_FailsOnTheRealClock(string scenario)
	{
		// Arrange
		await using LeaseCoordinatorContractHarness harness = GivesUpEarly(realTime: true);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => LeaseCoordinatorContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", violation.Message, StringComparison.Ordinal);
		Assert.Contains("gave up before half of its wait limit", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the same coordinator fails each scenario about the wait limit on a fake clock, where the early end is seen at once.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(WaitLimitScenarios))]
	public async Task Scenario_OnACoordinatorThatGivesUpEarly_FailsOnAFakeClock(string scenario)
	{
		// Arrange
		await using LeaseCoordinatorContractHarness harness = GivesUpEarly(realTime: false);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => LeaseCoordinatorContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.StartsWith(scenario + ": ", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the control of the tests above: the coordinator that waits for the limit passes the same scenarios on the real clock.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(WaitLimitScenarios))]
	public async Task Scenario_OnACoordinatorThatWaitsForTheLimit_PassesOnTheRealClock(string scenario)
	{
		// Arrange
		await using LeaseCoordinatorContractHarness harness = LeaseCoordinatorContractHarness.InProcess(realTime: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => LeaseCoordinatorContractScenarios.Find(scenario).RunAsync(harness, Ct));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>The in-process coordinator, which treats a finite wait limit as zero: a request for a taken slot ends at once with a <see cref="DeviceBusyException"/>.</summary>
	/// <param name="inner">The coordinator underneath.</param>
	private sealed class GivesUpEarlyCoordinator(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
	{
		/// <inheritdoc/>
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(request);

			bool finite = request.WaitTimeout > TimeSpan.Zero;
			return inner.AcquireAsync(finite ? request with { WaitTimeout = TimeSpan.Zero } : request, cancellationToken);
		}
	}
}
