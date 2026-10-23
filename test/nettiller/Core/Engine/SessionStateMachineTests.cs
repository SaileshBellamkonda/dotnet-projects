// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the state machine of a session: the order of its life, the one-operation rule, the poison flag, and the close.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionStateMachineTests
{
	private static SessionStateMachine ReadyMachine()
	{
		SessionStateMachine machine = new();
		machine.Authenticate();
		machine.Prepare();
		machine.Ready();
		return machine;
	}

	/// <summary>
	/// Verifies that a new machine is connecting and not poisoned.
	/// </summary>
	[Fact]
	public void New_StartsConnectingAndNotPoisoned()
	{
		// Arrange
		// Act
		SessionStateMachine machine = new();

		// Assert
		Assert.Equal(SessionState.Connecting, machine.State);
		Assert.False(machine.IsPoisoned);
		Assert.False(machine.IsClosingOrClosed);
		Assert.False(machine.IsClosed);
	}

	/// <summary>
	/// Verifies that the setup steps run in their fixed order and end ready.
	/// </summary>
	[Fact]
	public void Steps_InOrder_EndReady()
	{
		// Arrange
		SessionStateMachine machine = new();

		// Act
		machine.Authenticate();
		SessionState afterAuthenticate = machine.State;
		machine.Prepare();
		SessionState afterPrepare = machine.State;
		machine.Ready();

		// Assert
		Assert.Equal(SessionState.Authenticated, afterAuthenticate);
		Assert.Equal(SessionState.Preparing, afterPrepare);
		Assert.Equal(SessionState.Ready, machine.State);
	}

	/// <summary>
	/// Verifies that a step taken out of order is a defect that throws and changes nothing.
	/// </summary>
	[Fact]
	public void Prepare_BeforeAuthenticate_ThrowsAndKeepsTheState()
	{
		// Arrange
		SessionStateMachine machine = new();

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(machine.Prepare);

		// Assert
		Assert.Equal(SessionState.Connecting, machine.State);
		Assert.Equal("The session cannot take this step from the state it is in.", error.Message);
	}

	/// <summary>
	/// Verifies that an operation takes the session busy and back to ready.
	/// </summary>
	[Fact]
	public void BeginAndEnd_TakeTheSessionBusyAndBackToReady()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();

		// Act
		machine.Begin();
		SessionState busy = machine.State;
		machine.End();

		// Assert
		Assert.Equal(SessionState.Busy, busy);
		Assert.Equal(SessionState.Ready, machine.State);
	}

	/// <summary>
	/// Verifies that a second operation while one runs is refused with a fixed message.
	/// </summary>
	[Fact]
	public void Begin_WhileBusy_IsRefused()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();
		machine.Begin();

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(machine.Begin);

		// Assert
		Assert.Contains("one operation at a time", error.Message, StringComparison.Ordinal);
		Assert.Equal(SessionState.Busy, machine.State);
	}

	/// <summary>
	/// Verifies that an operation cannot start before the session is prepared.
	/// </summary>
	[Fact]
	public void Begin_BeforeReady_IsRefused()
	{
		// Arrange
		SessionStateMachine machine = new();
		machine.Authenticate();

		// Act
		InvalidOperationException error = Assert.Throws<InvalidOperationException>(machine.Begin);

		// Assert
		Assert.Contains("not ready", error.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that poison sticks, and that a poisoned session is still usable: it goes busy and returns to poisoned.
	/// </summary>
	[Fact]
	public void Poison_Sticks_AndTheSessionStillRunsOperations()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();

		// Act
		bool first = machine.Poison();
		bool second = machine.Poison();
		machine.Begin();
		SessionState busy = machine.State;
		machine.End();

		// Assert
		Assert.True(first);
		Assert.False(second);
		Assert.Equal(SessionState.Busy, busy);
		Assert.Equal(SessionState.Poisoned, machine.State);
		Assert.True(machine.IsPoisoned);
	}

	/// <summary>
	/// Verifies that a poison from another thread while an operation runs is kept when the operation ends.
	/// </summary>
	[Fact]
	public void Poison_WhileBusy_SurvivesTheEndOfTheOperation()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();
		machine.Begin();

		// Act
		bool changed = machine.Poison();
		machine.End();

		// Assert
		Assert.True(changed);
		Assert.Equal(SessionState.Poisoned, machine.State);
	}

	/// <summary>
	/// Verifies that exactly one caller starts the close and a second close attempt does not.
	/// </summary>
	[Fact]
	public void TryBeginClose_IsWonByOneCaller()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();

		// Act
		bool first = machine.TryBeginClose();
		bool second = machine.TryBeginClose();
		SessionState closing = machine.State;
		machine.Close();
		bool third = machine.TryBeginClose();

		// Assert
		Assert.True(first);
		Assert.False(second);
		Assert.False(third);
		Assert.Equal(SessionState.Closing, closing);
		Assert.Equal(SessionState.Closed, machine.State);
		Assert.True(machine.IsClosed);
		Assert.True(machine.IsClosingOrClosed);
	}

	/// <summary>
	/// Verifies that an operation on a closing or closed session is an <see cref="ObjectDisposedException"/>.
	/// </summary>
	[Fact]
	public void Begin_AfterClose_ThrowsObjectDisposed()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();
		_ = machine.TryBeginClose();

		// Act
		ObjectDisposedException closing = Assert.Throws<ObjectDisposedException>(machine.Begin);
		machine.Close();
		ObjectDisposedException closed = Assert.Throws<ObjectDisposedException>(machine.Begin);

		// Assert
		Assert.Equal(nameof(DeviceSession), closing.ObjectName);
		Assert.Equal(nameof(DeviceSession), closed.ObjectName);
	}

	/// <summary>
	/// Verifies that a close can start from any phase, so a failed open still releases its resources.
	/// </summary>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void TryBeginClose_DuringTheSetup_Succeeds(int steps)
	{
		// Arrange
		SessionStateMachine machine = new();
		if (steps >= 1)
		{
			machine.Authenticate();
		}

		if (steps >= 2)
		{
			machine.Prepare();
		}

		// Act
		bool started = machine.TryBeginClose();

		// Assert
		Assert.True(started);
		Assert.Equal(SessionState.Closing, machine.State);
	}

	/// <summary>
	/// Verifies that a session that is closing is no longer poisoned by a late failure: the flag would only hide the close.
	/// </summary>
	[Fact]
	public void Poison_AfterTheCloseStarted_ChangesNothing()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();
		_ = machine.TryBeginClose();

		// Act
		bool changed = machine.Poison();

		// Assert
		Assert.False(changed);
		Assert.False(machine.IsPoisoned);
	}

	/// <summary>
	/// Verifies that many concurrent operation starts let exactly one in.
	/// </summary>
	[Fact]
	public async Task Begin_Concurrently_LetsExactlyOneIn()
	{
		// Arrange
		SessionStateMachine machine = ReadyMachine();
		int winners = 0;
		int refused = 0;

		// Act
		await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(() =>
		{
			try
			{
				machine.Begin();
				_ = Interlocked.Increment(ref winners);
			}
			catch (InvalidOperationException)
			{
				_ = Interlocked.Increment(ref refused);
			}
		})));

		// Assert
		Assert.Equal(1, winners);
		Assert.Equal(31, refused);
	}
}
