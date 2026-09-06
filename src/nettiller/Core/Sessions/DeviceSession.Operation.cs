// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>The operation that the session is serving, which the client sets for the duration of each call.</content>
public sealed partial class DeviceSession
{
	private DeviceOperationContext? _operation;

	private int _commandsSent;

	/// <summary>Gets the operation that the session is serving: the context of the client call that is running on it, or of the call that opened it when a caller holds the session.</summary>
	/// <value>The context of the operation, with its kind, its device, its credential domain and its actor, or <see langword="null"/> when no client call is running on the session, as for a session that was built by hand.</value>
	/// <remarks>
	/// A session outlives the calls that use it (the session pool keeps it between calls, and a session that a caller holds serves many writes), so the operation is a slot that the client fills for the duration of one call and
	/// clears when the call ends, on every path, and never a property of the session itself: a pooled session that two calls with different actors use one after the other shows each call its own actor and none between them. A
	/// session that the client opened for a caller keeps the context of its opening until it is disposed.
	/// </remarks>
	internal DeviceOperationContext? CurrentOperation => Volatile.Read(ref _operation);

	/// <summary>Gets whether the session wrote a command of its caller to the device since the operation that it serves began.</summary>
	/// <value>
	/// <see langword="true"/> once a command that a caller sent on this session was handed to the device (<see cref="SendCommandAsync"/>, or <see cref="GetConfigAsync(ConfigSource, ConfigRetrievalOptions, CancellationToken)"/> with a command of the caller); <see langword="false"/> before, and after
	/// a new operation began on the session (<see cref="BeginOperation"/>). A dry run writes nothing and a command of the engine is not the caller's, so neither counts; the command does count whatever it says, because the session cannot tell a command that
	/// leaves the device alone from one that changes it.
	/// </value>
	/// <remarks>
	/// <para>
	/// The note is the session's own, so every caller sees it alike: a client batch, a caller-defined operation, a product step that sends one command at a time, a session that a caller holds, and a session that was built by hand. It lives as long as the operation
	/// the session serves: a session that a caller holds, or that was built by hand, keeps it until it is disposed, and a pooled session starts each call without it, because the client begins an operation on the session for every call it serves, so a call never
	/// inherits the commands that an earlier call ran on the session that it reuses. Two sessions never share it.
	/// </para>
	/// <para>The session reads it when the write gate refuses a command, to tell a refusal that left the device untouched from one that came after commands that ran.</para>
	/// </remarks>
	internal bool HasSentCommands => Volatile.Read(ref _commandsSent) != 0;

	private int _changesSent;

	/// <summary>Gets whether the session wrote something that changes the device since the operation that it serves began:
	/// a command of the caller that was not declared as reading (<see cref="CommandOptions.Intent"/>), a configuration
	/// line, a commit, a save, a raw write, or a command of a file transfer that creates, moves or deletes.</summary>
	/// <value><see langword="true"/> once such a write was handed to the device; <see langword="false"/> before, and after a new operation began on the session (<see cref="BeginOperation"/>).</value>
	/// <remarks>The session reads it, besides <see cref="HasSentCommands"/>, when the write gate refuses a command, so that the refusal does not say that the device is untouched. It does not decide whether a pooled session is kept.</remarks>
	internal bool HasSentChanges => Volatile.Read(ref _changesSent) != 0;

	/// <summary>Sets the operation that the session serves from now on, and forgets the commands that an earlier operation ran on it.</summary>
	/// <param name="operation">The context of the call that starts on the session.</param>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	internal void BeginOperation(DeviceOperationContext operation)
	{
		ArgumentNullException.ThrowIfNull(operation);

		// The note is cleared before the operation is published, so a command that the new call sends never sees the note of the call before it. It is not cleared when an operation ends: the client reads it after the end of the call that used a pooled session.
		Volatile.Write(ref _commandsSent, 0);
		Volatile.Write(ref _changesSent, 0);
		Volatile.Write(ref _operation, operation);
	}

	/// <summary>Clears the operation of the session when it is still the one that ended.</summary>
	/// <param name="operation">The context of the call that ended; a later call that already replaced it is left alone.</param>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	internal void EndOperation(DeviceOperationContext operation)
	{
		ArgumentNullException.ThrowIfNull(operation);

		_ = Interlocked.CompareExchange(ref _operation, null, operation);
	}
}
