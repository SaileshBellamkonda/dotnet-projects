// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiWaiter"/> on a fake clock: polling, bounded timeouts, and the clamp of the last sleep.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiWaiterTests
{
	private static SapGuiWaiter NewWaiter(SteppingTimeProvider time, TimeSpan? timeout = null, TimeSpan? poll = null) =>
		new(
			new SapGuiScriptingOptions
			{
				DefaultTimeout = timeout ?? TimeSpan.FromSeconds(30),
				PollInterval = poll ?? TimeSpan.FromMilliseconds(200),
			},
			time,
			NullLogger.Instance);

	/// <summary>
	/// Verifies that a condition that already holds returns without sleeping.
	/// </summary>
	[Fact]
	public void Until_ConditionHoldsImmediately_DoesNotSleep()
	{
		// Arrange
		SteppingTimeProvider time = new();
		SapGuiWaiter waiter = NewWaiter(time);

		// Act
		waiter.Until(() => true, null, "anything", TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(time.Delays);
	}

	/// <summary>
	/// Verifies that the waiter sleeps one poll interval between evaluations.
	/// </summary>
	[Fact]
	public void Until_ConditionHoldsAfterPolls_SleepsOnePollIntervalBetweenChecks()
	{
		// Arrange
		SteppingTimeProvider time = new();
		SapGuiWaiter waiter = NewWaiter(time);
		int evaluations = 0;

		// Act
		waiter.Until(() => ++evaluations == 4, null, "four polls", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(4, evaluations);
		Assert.Equal(3, time.Delays.Count);
		Assert.All(time.Delays, static delay => Assert.Equal(TimeSpan.FromMilliseconds(200), delay));
	}

	/// <summary>
	/// Verifies that a condition that never holds raises a timeout that names the condition and the limit.
	/// </summary>
	[Fact]
	public void Until_ConditionNeverHolds_ThrowsTimeoutWithConditionAndLimit()
	{
		// Arrange
		SteppingTimeProvider time = new();
		SapGuiWaiter waiter = NewWaiter(time);

		// Act
		SapGuiTimeoutException exception = Assert.Throws<SapGuiTimeoutException>(() => waiter.Until(() => false, TimeSpan.FromSeconds(1), "the moon", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the moon", exception.Condition);
		Assert.Equal(TimeSpan.FromSeconds(1), exception.Timeout);
		Assert.Equal(TimeSpan.FromSeconds(1), time.Elapsed);
	}

	/// <summary>
	/// Verifies that the last sleep is shortened so that the wait never overshoots its limit.
	/// </summary>
	[Fact]
	public void Until_PollLongerThanRemainingTime_ClampsTheLastSleep()
	{
		// Arrange
		SteppingTimeProvider time = new();
		SapGuiWaiter waiter = NewWaiter(time);

		// Act
		Assert.Throws<SapGuiTimeoutException>(() => waiter.Until(() => false, TimeSpan.FromMilliseconds(500), "clamp", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal([TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(100)], time.Delays);
	}

	/// <summary>
	/// Verifies that the default timeout applies when the caller passes none.
	/// </summary>
	[Fact]
	public void Until_NoTimeout_UsesTheDefaultTimeout()
	{
		// Arrange
		SteppingTimeProvider time = new();
		SapGuiWaiter waiter = NewWaiter(time, timeout: TimeSpan.FromSeconds(2), poll: TimeSpan.FromMilliseconds(500));

		// Act
		SapGuiTimeoutException exception = Assert.Throws<SapGuiTimeoutException>(() => waiter.Until(() => false, null, "default", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(2), exception.Timeout);
		Assert.Equal(TimeSpan.FromSeconds(2), time.Elapsed);
	}

	/// <summary>
	/// Verifies that a timeout that is not positive is rejected.
	/// </summary>
	/// <param name="milliseconds">The timeout in milliseconds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Until_NonPositiveTimeout_Throws(int milliseconds)
	{
		// Arrange
		SapGuiWaiter waiter = NewWaiter(new SteppingTimeProvider());

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => waiter.Until(() => true, TimeSpan.FromMilliseconds(milliseconds), "x", TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that a token that is already cancelled ends the wait before the condition is evaluated.
	/// </summary>
	[Fact]
	public void Until_TokenAlreadyCancelled_ThrowsWithoutEvaluating()
	{
		// Arrange
		SapGuiWaiter waiter = NewWaiter(new SteppingTimeProvider());
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();
		int evaluations = 0;

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => waiter.Until(() => ++evaluations > 0, null, "cancelled", cancellation.Token));
		Assert.Equal(0, evaluations);
	}

	/// <summary>
	/// Verifies that a cancellation between two polls ends the wait with a cancellation, not with a timeout.
	/// </summary>
	[Fact]
	public void For_CancelledBetweenPolls_ThrowsCancellation()
	{
		// Arrange
		SapGuiWaiter waiter = NewWaiter(new SteppingTimeProvider());
		using CancellationTokenSource cancellation = new();
		int calls = 0;

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => waiter.For<string>(
			() =>
			{
				if (++calls == 3)
				{
					cancellation.Cancel();
				}

				return null;
			},
			null,
			"value",
			cancellation.Token));
		Assert.Equal(3, calls);
	}

	/// <summary>
	/// Verifies that a cancellation ends a sleep that is in progress instead of after the poll interval.
	/// </summary>
	[Fact]
	public async Task Until_CancelledWhileSleeping_ThrowsWithoutWaitingForThePoll()
	{
		// Arrange
		SapGuiWaiter waiter = new(
			new SapGuiScriptingOptions { DefaultTimeout = TimeSpan.FromMinutes(20), PollInterval = TimeSpan.FromMinutes(10) },
			TimeProvider.System,
			NullLogger.Instance);
		using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(200));

		// Act
		Task wait = Task.Run(() => waiter.Until(static () => false, null, "never", cancellation.Token), TestContext.Current.CancellationToken);

		// Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that <c>For</c> returns the first value that the probe produces.
	/// </summary>
	[Fact]
	public void For_ProbeReturnsAfterPolls_ReturnsTheValue()
	{
		// Arrange
		SteppingTimeProvider time = new();
		SapGuiWaiter waiter = NewWaiter(time);
		int calls = 0;

		// Act
		string value = waiter.For(() => ++calls < 3 ? null : "ready", null, "value", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("ready", value);
		Assert.Equal(2, time.Delays.Count);
	}

	/// <summary>
	/// Verifies that <c>For</c> raises a timeout when the probe never produces a value.
	/// </summary>
	[Fact]
	public void For_ProbeNeverReturns_ThrowsTimeout()
	{
		// Arrange
		SapGuiWaiter waiter = NewWaiter(new SteppingTimeProvider());

		// Act & Assert
		Assert.Throws<SapGuiTimeoutException>(() => waiter.For<string>(() => null, TimeSpan.FromSeconds(1), "value", TestContext.Current.CancellationToken));
	}
}
