// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Testing;

public sealed partial class ContractCheckTests
{
	#region Bounded waits

	/// <summary>
	/// Verifies that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> returns for a task that has completed.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_OfACompletedTask_Returns()
	{
		// Arrange / Act
		Task completion = ContractCheck.CompletesWithinAsync(Task.CompletedTask, _generous, "done", TestContext.Current.CancellationToken);
		await completion;

		// Assert
		Assert.True(completion.IsCompletedSuccessfully);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> passes the exception of a faulted task on unchanged, also when that exception is a timeout of the task itself.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_OfAFaultedTask_PropagatesItsOwnException()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Act
		InvalidOperationException faulted = await Assert.ThrowsAsync<InvalidOperationException>(() => ContractCheck.CompletesWithinAsync(Task.FromException(new InvalidOperationException("boom")), _generous, "faulted", cancellationToken));
		TimeoutException ownTimeout = await Assert.ThrowsAsync<TimeoutException>(() => ContractCheck.CompletesWithinAsync(Task.FromException(new TimeoutException("its own")), _generous, "faulted", cancellationToken));

		// Assert
		Assert.Equal("boom", faulted.Message);
		Assert.Equal("its own", ownTimeout.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> fails with the bound when the task does not complete, and keeps the timeout as the inner exception.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_OfATaskThatNeverCompletes_FailsWithTheBound()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the wait", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the wait: did not complete within 40 ms.", hung.Message);
		Assert.IsType<TimeoutException>(hung.InnerException);
	}

	/// <summary>
	/// Verifies that the token that <see cref="ContractCheck.CompletesWithinAsync(Task, TimeSpan, string, CancellationToken)"/> receives abandons the wait: a cancelled token ends it with a cancellation, not with the bound.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsync_WithACancelledToken_EndsTheWaitWithACancellation()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the wait", cancelled.Token));

		// Assert
		Assert.Equal(cancelled.Token, thrown.CancellationToken);
	}

	/// <summary>
	/// Verifies that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> returns the result of the task.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_OfACompletedTask_ReturnsTheResult()
	{
		// Arrange / Act
		int result = await ContractCheck.CompletesWithinAsync(Task.FromResult(42), _generous, "answer", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(42, result);
	}

	/// <summary>
	/// Verifies that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> passes the exception of a faulted task on unchanged, also when that exception is a timeout of the task itself.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_OfAFaultedTask_PropagatesItsOwnException()
	{
		// Arrange / Act
		TimeoutException ownTimeout = await Assert.ThrowsAsync<TimeoutException>(() => ContractCheck.CompletesWithinAsync(Task.FromException<int>(new TimeoutException("its own")), _generous, "faulted", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("its own", ownTimeout.Message);
	}

	/// <summary>
	/// Verifies that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> fails with the bound when the task does not complete.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_OfATaskThatNeverCompletes_FailsWithTheBound()
	{
		// Arrange
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the answer", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the answer: did not complete within 40 ms.", hung.Message);
	}

	/// <summary>
	/// Verifies that the token that the generic <see cref="ContractCheck.CompletesWithinAsync{T}"/> receives abandons the wait: a cancelled token ends it with a cancellation, not with the bound.
	/// </summary>
	[Fact]
	public async Task CompletesWithinAsyncOfT_WithACancelledToken_EndsTheWaitWithACancellation()
	{
		// Arrange
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ContractCheck.CompletesWithinAsync(never.Task, _hang, "the wait", cancelled.Token));

		// Assert
		Assert.Equal(cancelled.Token, thrown.CancellationToken);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ReturnsWithinAsync"/> passes for a call that returns, and runs it off the calling thread.
	/// </summary>
	[Fact]
	public async Task ReturnsWithinAsync_OfACallThatReturns_Passes()
	{
		// Arrange
		bool ran = false;

		// Act
		await ContractCheck.ReturnsWithinAsync(() => ran = true, _generous, "quick", TestContext.Current.CancellationToken);

		// Assert
		Assert.True(ran);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ReturnsWithinAsync"/> fails with the bound for a call that blocks.
	/// </summary>
	[Fact]
	public async Task ReturnsWithinAsync_OfACallThatBlocks_FailsWithTheBound()
	{
		// Arrange
		using ManualResetEventSlim release = new(false);

		// Act
		ContractViolationException blocked = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ReturnsWithinAsync(() => release.Wait(TimeSpan.FromSeconds(30)), _hang, "the call", TestContext.Current.CancellationToken));
		release.Set();

		// Assert
		Assert.Equal("the call: did not complete within 40 ms.", blocked.Message);
	}

	#endregion

	#region Expected exceptions

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAsync{TException}"/> returns an exception of the type or of a derived type, whether the call throws through its task or at once.
	/// </summary>
	[Fact]
	public async Task ThrowsAsync_WithTheExpectedType_ReturnsTheException()
	{
		// Arrange / Act
		ArgumentException derived = await ContractCheck.ThrowsAsync<ArgumentException>(() => Task.FromException(new ArgumentNullException("p")), "derived");
		ArgumentException synchronous = await ContractCheck.ThrowsAsync<ArgumentException>(static () => throw new ArgumentException("at once"), "synchronous");

		// Assert
		Assert.IsType<ArgumentNullException>(derived);
		Assert.Equal("at once", synchronous.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAsync{TException}"/> names both types when another type is thrown, and says that nothing was thrown when the call returns.
	/// </summary>
	[Fact]
	public async Task ThrowsAsync_WithAnotherTypeAndWithNothing_NamesWhatHappened()
	{
		// Arrange
		InvalidOperationException other = new("other");

		// Act
		ContractViolationException wrongType = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAsync<ArgumentException>(() => Task.FromException(other), "the call"));
		ContractViolationException nothing = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAsync<ArgumentException>(static () => Task.CompletedTask, "the call"));

		// Assert
		Assert.Equal("the call: expected ArgumentException but InvalidOperationException was thrown.", wrongType.Message);
		Assert.Same(other, wrongType.InnerException);
		Assert.Equal("the call: expected ArgumentException but nothing was thrown.", nothing.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsWithinAsync{TException}"/> returns the exception when the call throws in time.
	/// </summary>
	[Fact]
	public async Task ThrowsWithinAsync_OfACallThatThrows_ReturnsTheException()
	{
		// Arrange / Act
		InvalidOperationException thrown = await ContractCheck.ThrowsWithinAsync<InvalidOperationException>(static () => Task.FromException(new InvalidOperationException("late")), _generous, "the call", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("late", thrown.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsWithinAsync{TException}"/> fails with the bound when the call hangs.
	/// </summary>
	[Fact]
	public async Task ThrowsWithinAsync_OfACallThatHangs_FailsWithTheBound()
	{
		// Arrange
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsWithinAsync<InvalidOperationException>(() => never.Task, _hang, "the hanging call", TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("the hanging call: did not complete within 40 ms.", hung.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAnyAsync"/> returns whatever was thrown, and fails when nothing was.
	/// </summary>
	[Fact]
	public async Task ThrowsAnyAsync_WithAThrowingAndANormalCall_ReturnsOrFails()
	{
		// Arrange / Act
		Exception thrown = await ContractCheck.ThrowsAnyAsync(static () => Task.FromException(new FormatException("any")), "the call");
		ContractViolationException nothing = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAnyAsync(static () => Task.CompletedTask, "the call"));

		// Assert
		Assert.Equal("any", thrown.Message);
		Assert.Equal("the call: expected an exception but nothing was thrown.", nothing.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.ThrowsAnyWithinAsync"/> returns whatever was thrown in time, and fails with the bound when the call hangs.
	/// </summary>
	[Fact]
	public async Task ThrowsAnyWithinAsync_WithAThrowingAndAHangingCall_ReturnsOrFailsWithTheBound()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Exception thrownInTime = await ContractCheck.ThrowsAnyWithinAsync(static () => Task.FromException(new FormatException("in time")), _generous, "the call", cancellationToken);
		ContractViolationException hung = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.ThrowsAnyWithinAsync(() => never.Task, _hang, "the hanging call", cancellationToken));

		// Assert
		Assert.Equal("in time", thrownInTime.Message);
		Assert.Equal("the hanging call: did not complete within 40 ms.", hung.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Throws{TException}"/> returns an exception of the type or of a derived type.
	/// </summary>
	[Fact]
	public void Throws_WithTheExpectedType_ReturnsTheException()
	{
		// Arrange / Act
		ArgumentException derived = ContractCheck.Throws<ArgumentException>(static () => throw new ArgumentNullException("p"), "derived");

		// Assert
		Assert.IsType<ArgumentNullException>(derived);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.Throws{TException}"/> names both types when another type is thrown, and says that nothing was thrown when the call returns.
	/// </summary>
	[Fact]
	public void Throws_WithAnotherTypeAndWithNothing_NamesWhatHappened()
	{
		// Arrange
		InvalidOperationException other = new("other");

		// Act
		ContractViolationException wrongType = Assert.Throws<ContractViolationException>(() => ContractCheck.Throws<ArgumentException>(() => throw other, "the call"));
		ContractViolationException nothing = Assert.Throws<ContractViolationException>(static () => ContractCheck.Throws<ArgumentException>(static () => { }, "the call"));

		// Assert
		Assert.Equal("the call: expected ArgumentException but InvalidOperationException was thrown.", wrongType.Message);
		Assert.Same(other, wrongType.InnerException);
		Assert.Equal("the call: expected ArgumentException but nothing was thrown.", nothing.Message);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.DoesNotThrowAsync"/> passes for a call that completes and turns any other exception into a violation that names its type.
	/// </summary>
	[Fact]
	public async Task DoesNotThrowAsync_OfCompletingAndThrowingCalls_WrapsTheForeignException()
	{
		// Arrange
		InvalidOperationException foreign = new("foreign");

		// Act
		await ContractCheck.DoesNotThrowAsync(static () => Task.CompletedTask, "quiet");
		ContractViolationException wrapped = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.DoesNotThrowAsync(() => Task.FromException(foreign), "the call"));

		// Assert
		Assert.Equal("the call: expected to complete but InvalidOperationException was thrown.", wrapped.Message);
		Assert.Same(foreign, wrapped.InnerException);
	}

	/// <summary>
	/// Verifies that <see cref="ContractCheck.DoesNotThrowAsync"/> leaves a violation or a not-applicable ending of the call itself as it is.
	/// </summary>
	[Fact]
	public async Task DoesNotThrowAsync_OfACallThatEndsTheScenario_LeavesTheEndingAsItIs()
	{
		// Arrange
		ContractViolationException violation = new("inner violation");
		ContractNotApplicableException notApplicable = new("inner reason");

		// Act
		ContractViolationException sameViolation = await Assert.ThrowsAsync<ContractViolationException>(() => ContractCheck.DoesNotThrowAsync(() => Task.FromException(violation), "the call"));
		ContractNotApplicableException sameReason = await Assert.ThrowsAsync<ContractNotApplicableException>(() => ContractCheck.DoesNotThrowAsync(() => Task.FromException(notApplicable), "the call"));

		// Assert
		Assert.Same(violation, sameViolation);
		Assert.Same(notApplicable, sameReason);
	}

	#endregion
}
