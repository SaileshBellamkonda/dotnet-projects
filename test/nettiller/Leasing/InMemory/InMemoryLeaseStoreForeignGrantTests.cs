// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// Tests of the release of a grant the store does not hold.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryLeaseStoreForeignGrantTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that releasing a grant of an unknown key, or one with a fencing token that no holder of its key has, frees nothing.
	/// </summary>
	/// <param name="key">The key of the released grant.</param>
	[Theory]
	[InlineData("SW01.EXAMPLE:22")]
	[InlineData("SW02.EXAMPLE:22")]
	public async Task ReleaseAsync_OfAGrantTheStoreDoesNotHold_FreesNothing(string key)
	{
		// Arrange
		InMemoryLeaseStore store = new(new ManualTimeProvider());
		DeviceLeaseClaim claim = new() { Key = "SW01.EXAMPLE:22", Capacity = 1, Ttl = TimeSpan.FromSeconds(30) };
		DeviceLeaseGrant held = (await store.TryAcquireAsync(claim, Ct)).Grant!;

		// Act
		await store.ReleaseAsync(held with { Key = key, FenceToken = held.FenceToken + 1 }, Ct);

		// Assert
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, (await store.TryAcquireAsync(claim, Ct)).Status);
		Assert.True(await store.RenewAsync(held, Ct));
	}
}
