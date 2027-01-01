// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.AgentDotNet.QuickStart;

/// <summary>
/// Concurrency tests of <see cref="SeatMap"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SeatMapTests
{
	/// <summary>
	/// Verifies that two bookings that together want more than is free never both succeed, whatever the schedule.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	[Fact]
	public async Task TryReserveAsync_TwoBookingsForTooManySeats_OnlyOneSucceeds()
	{
		ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(
			static async () =>
			{
				SeatMap seats = new(10);
				bool[] taken = await Task.WhenAll(seats.TryReserveAsync(6), seats.TryReserveAsync(6)).ConfigureAwait(true);

				Assert.Single(taken, static succeeded => succeeded);
				Assert.Equal(4, seats.Free);
			},
			new ConcurrencyTestOptions { TestName = $"{typeof(SeatMapTests).FullName}.{nameof(TryReserveAsync_TwoBookingsForTooManySeats_OnlyOneSucceeds)}" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.True(
			result.Verdict == ConcurrencyVerdict.Passed,
			$"{result.Verdict}, seed {result.Seed}, trace {result.TracePath}: {string.Join("; ", result.Bugs.Concat(result.Reasons))}");
	}
}
