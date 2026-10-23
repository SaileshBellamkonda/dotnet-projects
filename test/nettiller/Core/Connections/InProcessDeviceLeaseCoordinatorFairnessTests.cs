// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Stress test of <see cref="InProcessDeviceLeaseCoordinator"/> fairness: whether a stream of ordinary one-slot acquire and release cycles can starve a concurrent two-slot acquisition (the shape a file
/// transfer uses) indefinitely.
/// </summary>
/// <remarks>
/// Uses the real clock and real OS scheduling (not <see cref="ManualTimeProvider"/>): starvation is a scheduling property of <see cref="SemaphoreSlim"/> under contention, not something a fake clock can
/// reproduce. The two-slot acquisition is given a generous but finite wait limit so that real starvation shows up as a <see cref="DeviceBusyException"/> instead of hanging the test run. Many one-slot
/// workers running concurrently with one two-slot acquisition did not starve it in testing (each worker's own slot requests, and the two-slot acquisition's per-slot requests, ultimately queue on the same
/// <see cref="SemaphoreSlim.WaitAsync()"/> order once an immediate attempt fails), so this test stays as coverage in case a future change introduces the starvation it checks for.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InProcessDeviceLeaseCoordinatorFairnessTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a two-slot acquisition completes within a generous real-time bound while many concurrent one-slot acquire and release cycles keep churning the same two slots, and that the churn was
	/// still going on when the two-slot request finished (so a pass is not merely an idle coordinator).
	/// </summary>
	[Fact]
	public async Task AcquireAsync_TwoSlotsUnderChurnOfOneSlotAcquisitions_CompletesWithoutStarvingAndChurnStaysActive()
	{
		// Arrange: capacity 2 (the smallest capacity a two-slot acquisition can use), a real clock, and a churn of many single-slot workers that release what they take at once.
		const string KEY = "sw01:22";
		const int CAPACITY = 2;
		const int CHURNERS = 12;
		InProcessDeviceLeaseCoordinator coordinator = new();
		using CancellationTokenSource stop = new();
		CancellationToken churnToken = stop.Token;
		long[] iterations = new long[CHURNERS];
		DeviceLeaseRequest churnRequest = new() { Key = KEY, Capacity = CAPACITY, WaitTimeout = TimeSpan.FromMilliseconds(200) };

		async Task ChurnAsync(int index)
		{
			while (!churnToken.IsCancellationRequested)
			{
				try
				{
					await using DeviceLease lease = await coordinator.AcquireAsync(churnRequest, Ct).ConfigureAwait(false);
					await Task.Yield();
				}
				catch (DeviceBusyException)
				{
					// A worker that loses a race to another worker or to the two-slot acquisition is expected; it just retries.
				}

				_ = Interlocked.Increment(ref iterations[index]);
			}
		}

		Task[] churners = [.. Enumerable.Range(0, CHURNERS).Select(index => Task.Run(() => ChurnAsync(index), Ct))];

		// Let the churn establish real contention before the two-slot acquisition joins it: wait for the first progress of the workers, because a fixed pause is not enough on a machine that starts its
		// thread-pool threads late.
		using CancellationTokenSource warmUpLimit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		warmUpLimit.CancelAfter(TimeSpan.FromSeconds(10));
		using PeriodicTimer warmUp = new(TimeSpan.FromMilliseconds(100));
		long[] before;
		do
		{
			_ = await warmUp.WaitForNextTickAsync(warmUpLimit.Token);
			before = [.. iterations];
		}
		while (before.Sum() == 0);

		// Act: the churn keeps running for the whole real-time span this await covers, so a slow or starved acquisition sees the iteration counts climb under it.
		await using DeviceLease transfer = await coordinator.AcquireAsync(churnRequest with { WaitTimeout = TimeSpan.FromSeconds(5), Slots = 2 }, Ct);
		long[] after = [.. iterations];

		// Assert: the acquisition completed without a DeviceBusyException, and the churn made real progress while it waited.
		await stop.CancelAsync();
		await Task.WhenAll(churners);
		Assert.True(before.Sum() > 0, "The churn made no progress before the two-slot acquisition even started.");
		Assert.True(after.Sum() > before.Sum(), "The churn made no further progress while the two-slot acquisition was waiting for its slots.");
		Assert.Equal(2, transfer.Slots);
	}
}
