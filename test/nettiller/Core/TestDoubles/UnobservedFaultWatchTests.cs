// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="UnobservedFaultWatch"/>: the positive control of the tests that claim a late failure is read and dropped. A watch that cannot see a fault nobody read would let those tests pass whatever the
/// code under test does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UnobservedFaultWatchTests
{
	private const string DROPPED = "watch-test: a fault nobody read";

	private const string READ = "watch-test: a fault that was read";

	private const string OTHER = "watch-test: the fault of another scenario";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a task that faults and is dropped without anybody reading its exception is counted once it has been collected.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Count_OfATaskThatFaultedAndWasNeverRead_IsOne()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(DROPPED);

		// Act
		Fault(DROPPED, read: false);
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(1, watch.Count);
	}

	/// <summary>
	/// Verifies that a task whose exception was read before it was dropped is not counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Count_OfATaskWhoseFaultWasRead_IsZero()
	{
		// Arrange
		using UnobservedFaultWatch watch = new(READ);

		// Act
		Fault(READ, read: true);
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
	}

	/// <summary>
	/// Verifies that only a fault with the marker is counted, so scenarios that run side by side do not see each other.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Count_IgnoresTheFaultOfAnotherScenario()
	{
		// Arrange
		using UnobservedFaultWatch watch = new("watch-test: a marker that nothing faults with");

		// Act
		Fault(OTHER, read: false);
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
	}

	/// <summary>
	/// Verifies that the arguments are checked and that a watch that was disposed stops counting.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Dispose_StopsCounting_AndTheMarkerIsRequired()
	{
		// Arrange
		UnobservedFaultWatch watch = new("watch-test: a fault after the dispose");
		watch.Dispose();

		// Act
		Fault("watch-test: a fault after the dispose", read: false);
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
		Assert.Throws<ArgumentException>(() => new UnobservedFaultWatch(string.Empty));
		Assert.Throws<ArgumentNullException>(() => new UnobservedFaultWatch(null!));
	}

	// Nothing may hold the task after the call, as in a write that was given up on.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Fault(string message, bool read)
	{
		TaskCompletionSource source = new(TaskCreationOptions.RunContinuationsAsynchronously);
		source.SetException(new InvalidOperationException(message));
		if (read)
		{
			_ = source.Task.Exception;
		}
	}
}
