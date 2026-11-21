// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Runs the lease store scenarios of the package against stores that are written in this project and fail, so that the package itself shows that a scenario fails, with the call named, when the store throws
/// where the contract demands an answer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LeaseStoreContractRunTests
{
	/// <summary>
	/// Verifies that a store that throws from the claim fails a scenario that claims a slot, with the type of the exception.
	/// </summary>
	[Fact]
	public async Task ClaimScenario_OnAStoreThatThrowsFromTheClaim_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Call.TryAcquire);

		// Act
		ContractViolationException violation = await Violation(harness, "TryAcquire_OnAFreeKey_GrantsTheClaimedSlotsAndTtl");

		// Assert
		Assert.Contains("expected an answer but InvalidOperationException was thrown", violation.Message, StringComparison.Ordinal);
		Assert.IsType<InvalidOperationException>(violation.InnerException!.InnerException);
	}

	/// <summary>
	/// Verifies that a store that throws from the renewal fails a scenario that renews a grant, with the type of the exception.
	/// </summary>
	[Fact]
	public async Task RenewalScenario_OnAStoreThatThrowsFromTheRenewal_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Call.Renew);

		// Act
		ContractViolationException violation = await Violation(harness, "Renew_BeforeTheTtlRunsOut_ReturnsTrueAndExtendsFromNow");

		// Assert
		Assert.Contains("expected an answer but InvalidOperationException was thrown", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a store that throws from the release fails a scenario that releases a grant, with the type of the exception.
	/// </summary>
	[Fact]
	public async Task ReleaseScenario_OnAStoreThatThrowsFromTheRelease_FailsWithTheTypeOfTheException()
	{
		// Arrange
		await using Harness harness = new(Call.Release);

		// Act
		ContractViolationException violation = await Violation(harness, "Renew_ForAReleasedGrant_ReturnsFalse");

		// Assert
		Assert.Contains("expected the slots to be released but InvalidOperationException was thrown", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the lookup of a scenario refuses a name that no scenario has and a name that is missing or blank.
	/// </summary>
	[Fact]
	public void Find_WithAnUnknownOrABlankName_Refuses()
	{
		// Arrange / Act
		ArgumentException unknown = Assert.Throws<ArgumentException>(static () => LeaseStoreContractScenarios.Find("no such scenario"));
		ArgumentException blank = Assert.Throws<ArgumentException>(static () => LeaseStoreContractScenarios.Find(" "));

		// Assert
		Assert.Equal("name", unknown.ParamName);
		Assert.Contains("no such scenario", unknown.Message, StringComparison.Ordinal);
		Assert.Equal("name", blank.ParamName);
	}

	private static async Task<ContractViolationException> Violation(Harness harness, string name) =>
		await Assert.ThrowsAsync<ContractViolationException>(() => LeaseStoreContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken));

	// The call of the store that throws.
	private enum Call
	{
		TryAcquire,
		Renew,
		Release,
	}

	// A store that grants every claim and throws from one of its calls.
	private sealed class FailingStore(Call failing) : IDeviceLeaseStore
	{
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(claim);

			if (failing == Call.TryAcquire)
			{
				throw new InvalidOperationException("The store is down.");
			}

			DeviceLeaseGrant grant = new() { Key = claim.Key, Slots = Math.Min(claim.Slots, claim.Capacity), FenceToken = 1, Ttl = claim.Ttl };
			return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = grant });
		}

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(grant);

			return failing == Call.Renew ? throw new InvalidOperationException("The store is down.") : ValueTask.FromResult(true);
		}

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(grant);

			return failing == Call.Release ? throw new InvalidOperationException("The store is down.") : ValueTask.CompletedTask;
		}
	}

	private sealed class Harness(Call failing) : ILeaseStoreContractHarness
	{
		public LeaseStoreContractCapabilities Capabilities { get; } = new() { ExpiresInRealTime = false, IsSharedAcrossProcesses = false };

		public IDeviceLeaseStore Store { get; } = new FailingStore(failing);

		public TimeProvider TimeProvider { get; } = new ManualTimeProvider();

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
