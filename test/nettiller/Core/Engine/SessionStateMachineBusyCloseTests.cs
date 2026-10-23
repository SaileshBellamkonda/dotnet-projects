// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the close of a session that starts while an operation runs: new operations are refused at once, the closer learns when the operation ended, and only the operation itself can still poison the session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionStateMachineBusyCloseTests
{
	private static SessionStateMachine BusyMachine()
	{
		SessionStateMachine machine = new();
		machine.Authenticate();
		machine.Prepare();
		machine.Ready();
		machine.Begin();
		return machine;
	}

	/// <summary>
	/// Verifies that a close that finds an operation running reports it, refuses new operations with the exception of a closed session, and leaves the closer waiting for the operation.
	/// </summary>
	[Fact]
	public void TryBeginClose_WhileAnOperationRuns_ReportsItAndRefusesNewOperations()
	{
		// Arrange
		SessionStateMachine machine = BusyMachine();

		// Act
		bool started = machine.TryBeginClose(out bool wasBusy);
		bool second = machine.TryBeginClose(out bool secondWasBusy);

		// Assert
		Assert.True(started);
		Assert.True(wasBusy);
		Assert.False(second);
		Assert.False(secondWasBusy);
		Assert.Equal(SessionState.Closing, machine.State);
		Assert.True(machine.IsClosingOrClosed);
		Assert.False(machine.OperationEnded.IsCompleted);
		_ = Assert.Throws<ObjectDisposedException>(machine.Begin);
	}

	/// <summary>
	/// Verifies that ending the operation completes the wait of the closer, once, and leaves the machine closing.
	/// </summary>
	[Fact]
	public void End_AfterABusyClose_CompletesOperationEnded()
	{
		// Arrange
		SessionStateMachine machine = BusyMachine();
		_ = machine.TryBeginClose(out _);

		// Act
		machine.End();
		machine.End();

		// Assert
		Assert.True(machine.OperationEnded.IsCompletedSuccessfully);
		Assert.Equal(SessionState.Closing, machine.State);
		Assert.False(machine.IsClosed);
	}

	/// <summary>
	/// Verifies that a close that finds the machine idle does not wait for an operation and is not reported as busy.
	/// </summary>
	[Fact]
	public void TryBeginClose_WhileIdle_IsNotBusy()
	{
		// Arrange
		SessionStateMachine machine = BusyMachine();
		machine.End();

		// Act
		bool started = machine.TryBeginClose(out bool wasBusy);
		machine.End();

		// Assert
		Assert.True(started);
		Assert.False(wasBusy);
		Assert.False(machine.OperationEnded.IsCompleted);
	}

	/// <summary>
	/// Verifies that the operation that is still running can poison the session while the close waits for it, and that nothing poisons it once the operation ended.
	/// </summary>
	[Fact]
	public void Poison_WhileTheOperationOfABusyCloseRuns_ChangesTheFlagOnlyUntilItEnded()
	{
		// Arrange
		SessionStateMachine machine = BusyMachine();
		_ = machine.TryBeginClose(out _);
		SessionStateMachine ended = BusyMachine();
		_ = ended.TryBeginClose(out _);
		ended.End();

		// Act
		bool whileRunning = machine.Poison();
		bool afterEnd = ended.Poison();

		// Assert
		Assert.True(whileRunning);
		Assert.True(machine.IsPoisoned);
		Assert.False(afterEnd);
		Assert.False(ended.IsPoisoned);
	}

	/// <summary>
	/// Verifies that a close that gave up waiting (the machine is closed) lets a late <see cref="SessionStateMachine.End"/> pass without a change of state.
	/// </summary>
	[Fact]
	public void End_AfterTheBusyCloseFinished_LeavesTheMachineClosed()
	{
		// Arrange
		SessionStateMachine machine = BusyMachine();
		_ = machine.TryBeginClose(out _);
		machine.Close();

		// Act
		machine.End();

		// Assert
		Assert.Equal(SessionState.Closed, machine.State);
		Assert.True(machine.IsClosed);
	}
}
