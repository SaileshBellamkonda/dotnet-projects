// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The state machine of a session: which step of its life it is in, whether it runs an operation, and whether the engine can still vouch for the shell.
/// </summary>
/// <remarks>
/// <para>
/// The phase and the poison flag are two values, so a poisoned session that runs one more operation goes <see cref="SessionState.Busy"/> and back to <see cref="SessionState.Poisoned"/>.
/// Every transition is an atomic compare-and-set, which makes a second concurrent operation, a double close, and a poison from another thread safe without a lock.
/// A transition that the life of a session does not allow throws <see cref="InvalidOperationException"/> with a fixed message: it is a defect of the engine, never of the device.
/// </para>
/// <para>
/// A close that finds an operation running does not wait inside the state machine: the phase becomes draining (reported as <see cref="SessionState.Closing"/>), so no new operation can start, and the
/// closer waits on <see cref="OperationEnded"/>, which the operation completes when it ends. While the operation still runs, its own failure can poison the session; once it ended, the close alone decides.
/// </para>
/// </remarks>
internal sealed class SessionStateMachine
{
	private const int CONNECTING = 0;

	private const int AUTHENTICATED = 1;

	private const int PREPARING = 2;

	private const int IDLE = 3;

	private const int BUSY = 4;

	// A close started while an operation ran: new operations are refused, and the operation has not ended yet.
	private const int DRAINING = 5;

	private const int CLOSING = 6;

	private const int CLOSED = 7;

	private readonly TaskCompletionSource _operationEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _phase;

	private int _poisoned;

	/// <summary>Gets the state of the session.</summary>
	/// <value>The state; <see cref="SessionState.Poisoned"/> only while the session is idle.</value>
	internal SessionState State => Volatile.Read(ref _phase) switch
	{
		CONNECTING => SessionState.Connecting,
		AUTHENTICATED => SessionState.Authenticated,
		PREPARING => SessionState.Preparing,
		IDLE => IsPoisoned ? SessionState.Poisoned : SessionState.Ready,
		BUSY => SessionState.Busy,
		DRAINING or CLOSING => SessionState.Closing,
		_ => SessionState.Closed,
	};

	/// <summary>Gets a value indicating whether the engine can no longer vouch for the state of the shell.</summary>
	/// <value><see langword="true"/> once the session was poisoned; it never becomes <see langword="false"/> again.</value>
	internal bool IsPoisoned => Volatile.Read(ref _poisoned) != 0;

	/// <summary>Gets a value indicating whether the session is closing or closed.</summary>
	/// <value><see langword="true"/> when no operation may start.</value>
	internal bool IsClosingOrClosed => Volatile.Read(ref _phase) >= DRAINING;

	/// <summary>Gets a value indicating whether the session is closed.</summary>
	/// <value><see langword="true"/> once the close has finished.</value>
	internal bool IsClosed => Volatile.Read(ref _phase) == CLOSED;

	/// <summary>Gets a task that completes when the operation that was running when the close started has ended.</summary>
	/// <value>A task that never faults. It completes only for a close that found an operation running (<c>wasBusy</c> of <see cref="TryBeginClose(out bool)"/>); it is meaningless for any other close.</value>
	internal Task OperationEnded => _operationEnded.Task;

	/// <summary>Moves a connecting session to authenticated.</summary>
	/// <exception cref="InvalidOperationException">Thrown when the session is not connecting.</exception>
	internal void Authenticate() => Advance(CONNECTING, AUTHENTICATED);

	/// <summary>Moves an authenticated session to preparing.</summary>
	/// <exception cref="InvalidOperationException">Thrown when the session is not authenticated.</exception>
	internal void Prepare() => Advance(AUTHENTICATED, PREPARING);

	/// <summary>Moves a preparing session to ready.</summary>
	/// <exception cref="InvalidOperationException">Thrown when the session is not preparing.</exception>
	internal void Ready() => Advance(PREPARING, IDLE);

	/// <summary>Starts an operation: the session must be idle.</summary>
	/// <exception cref="InvalidOperationException">Thrown when an operation is already running, or the session is not yet prepared.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the session is closing or closed; the caller supplies the object name.</exception>
	internal void Begin()
	{
		int previous = Interlocked.CompareExchange(ref _phase, BUSY, IDLE);
		if (previous == IDLE)
		{
			return;
		}

		throw previous switch
		{
			BUSY => new InvalidOperationException("A session runs one operation at a time: wait for the running operation to finish."),
			DRAINING or CLOSING or CLOSED => new ObjectDisposedException(nameof(DeviceSession)),
			_ => new InvalidOperationException("The session is not ready for an operation yet."),
		};
	}

	/// <summary>Ends the running operation and returns the session to idle, or, when a close started meanwhile, tells the close that the operation let go.</summary>
	internal void End()
	{
		int previous = Interlocked.CompareExchange(ref _phase, IDLE, BUSY);
		if (previous == DRAINING)
		{
			// From here on the close alone decides what the session is, so a late failure no longer poisons it.
			_ = Interlocked.CompareExchange(ref _phase, CLOSING, DRAINING);
			_ = _operationEnded.TrySetResult();
		}
	}

	/// <summary>Marks the session as one whose shell state is not known.</summary>
	/// <returns><see langword="true"/> when this call changed the flag; <see langword="false"/> when it was already set or the session is closing, unless the operation that was running when the close started has not ended yet.</returns>
	internal bool Poison() => Volatile.Read(ref _phase) < CLOSING && Interlocked.Exchange(ref _poisoned, 1) == 0;

	/// <summary>Starts the close of the session.</summary>
	/// <returns><see langword="true"/> for the one caller that started the close; <see langword="false"/> when it is already closing or closed.</returns>
	internal bool TryBeginClose() => TryBeginClose(out _);

	/// <summary>Starts the close of the session.</summary>
	/// <param name="wasBusy"><see langword="true"/> when an operation was running: it keeps running, no new one can start, and <see cref="OperationEnded"/> completes when it ends.</param>
	/// <returns><see langword="true"/> for the one caller that started the close; <see langword="false"/> when it is already closing or closed.</returns>
	internal bool TryBeginClose(out bool wasBusy)
	{
		while (true)
		{
			int current = Volatile.Read(ref _phase);
			if (current >= DRAINING)
			{
				wasBusy = false;
				return false;
			}

			if (Interlocked.CompareExchange(ref _phase, current == BUSY ? DRAINING : CLOSING, current) == current)
			{
				wasBusy = current == BUSY;
				return true;
			}
		}
	}

	/// <summary>Ends the close: the session is closed.</summary>
	internal void Close() => Volatile.Write(ref _phase, CLOSED);

	private void Advance(int from, int to)
	{
		if (Interlocked.CompareExchange(ref _phase, to, from) != from)
		{
			throw new InvalidOperationException("The session cannot take this step from the state it is in.");
		}
	}
}
