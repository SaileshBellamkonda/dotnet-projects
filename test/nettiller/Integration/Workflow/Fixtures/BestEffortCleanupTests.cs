// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Hermetic tests of <see cref="BestEffortCleanup"/>: the cleanup of a test runs whatever the body did, and it never replaces the failure of the body.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BestEffortCleanupTests
{
	private static readonly TimeSpan _generous = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Verifies that when the body fails an assertion and the cleanup then fails one of its own, the test reports the failure of the body, and the cleanup still ran: the bug this guards
	/// against was a cleanup in a <c>finally</c> block whose assertion failure replaced the one already in flight.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyFailsAndTheCleanupFailsAnAssertion_ReportsTheFailureOfTheBody()
	{
		// Arrange
		bool cleanedUp = false;
		Exception primary = new InvalidOperationException("the body failed");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => BestEffortCleanup.RunAsync(
			() => Task.FromException(primary),
			_ =>
			{
				cleanedUp = true;
				Assert.Fail("the cleanup found something");
				return Task.CompletedTask;
			},
			_generous));

		// Assert
		Assert.Same(primary, failure);
		Assert.True(cleanedUp);
	}

	/// <summary>
	/// Verifies that the failure of the body is reported unchanged when the cleanup succeeds.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyFailsAndTheCleanupSucceeds_ReportsTheFailureOfTheBody()
	{
		// Arrange
		bool cleanedUp = false;
		Exception primary = new InvalidOperationException("the body failed");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => BestEffortCleanup.RunAsync(
			() => Task.FromException(primary),
			_ =>
			{
				cleanedUp = true;
				return Task.CompletedTask;
			},
			_generous));

		// Assert
		Assert.Same(primary, failure);
		Assert.True(cleanedUp);
	}

	/// <summary>
	/// Verifies that an assertion that fails in the cleanup of a body that succeeded is a finding and surfaces: nothing is hidden by it, and a secret in the history of the cleanup run
	/// must fail the test.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodySucceedsAndTheCleanupFailsAnAssertion_ReportsTheAssertion()
	{
		// Act
		Exception? failure = await Record.ExceptionAsync(() => BestEffortCleanup.RunAsync(
			() => Task.CompletedTask,
			_ =>
			{
				Assert.Fail("the cleanup found something");
				return Task.CompletedTask;
			},
			_generous));

		// Assert
		Assert.NotNull(failure);
		Assert.IsAssignableFrom<Xunit.Sdk.XunitException>(failure);
		Assert.Contains("the cleanup found something", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a cleanup that is cancelled or that times out is never a finding, whether or not the body succeeded.
	/// </summary>
	/// <param name="bodyFails">Whether the body throws.</param>
	/// <param name="cleanupThrowsTimeout">Whether the cleanup throws <see cref="TimeoutException"/> (otherwise <see cref="OperationCanceledException"/>).</param>
	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task RunAsync_WhenTheCleanupIsCancelledOrTimesOut_IsNotAFinding(bool bodyFails, bool cleanupThrowsTimeout)
	{
		// Arrange
		Exception primary = new InvalidOperationException("the body failed");

		// Act
		Exception? failure = await Record.ExceptionAsync(() => BestEffortCleanup.RunAsync(
			() => bodyFails ? Task.FromException(primary) : Task.CompletedTask,
			_ => Task.FromException(cleanupThrowsTimeout ? new TimeoutException() : new OperationCanceledException()),
			_generous));

		// Assert
		if (bodyFails)
		{
			Assert.Same(primary, failure);
		}
		else
		{
			Assert.Null(failure);
		}
	}

	/// <summary>
	/// Verifies that the cleanup is given a token that the timeout cancels (a zero timeout cancels it at once, so the test does not wait), and that it is not a finding when the cleanup
	/// stops because of it.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheCleanupTimeoutHasPassed_CancelsTheTokenOfTheCleanup()
	{
		// Arrange
		bool cancelled = false;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => BestEffortCleanup.RunAsync(
			() => Task.CompletedTask,
			token =>
			{
				cancelled = token.IsCancellationRequested;
				token.ThrowIfCancellationRequested();
				return Task.CompletedTask;
			},
			TimeSpan.Zero));

		// Assert
		Assert.True(cancelled);
		Assert.Null(failure);
	}
}
