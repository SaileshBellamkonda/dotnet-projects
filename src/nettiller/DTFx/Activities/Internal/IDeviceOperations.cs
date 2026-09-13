// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// The device operations that the flows which need one session for several steps (the configuration guard, apply and rollback, and command sequences) use.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SessionDeviceRunner"/> backs this with one <see cref="DeviceSession"/> per flow, opened through
/// <see cref="INetTillerClient.ExecuteAsync{T}"/>. The interface exists so the activity flows can be tested over a fake
/// <see cref="INetTillerClient"/>, which cannot create a <see cref="DeviceSession"/>.
/// </para>
/// <para>
/// It is deliberately the narrow part of the session that those flows use and nothing else: single-step operations (a command, a probe, a snapshot, a transfer, a save) go straight to the client, where its filters,
/// telemetry and failure data apply, and a configuration snapshot is the client's own <see cref="ConfigSnapshot"/>.
/// </para>
/// </remarks>
internal interface IDeviceOperations
{
	/// <summary>
	/// Gets how many configuration lines the most recent <see cref="SendConfigAsync"/> call wrote to the device.
	/// </summary>
	/// <value>
	/// The count of the most recent call (<see cref="DeviceSession.ConfigLinesSent"/>): <c>0</c> until a call wrote its first line, so a failure
	/// with a value of <c>0</c> happened before the device received any configuration line. Each call resets it, the rollback's own send
	/// included, so a caller reads it right after the send it asks about.
	/// </value>
	int ConfigLinesSent { get; }

	/// <summary>
	/// Tells the session that an operation ended, or is about to end, with <paramref name="exception"/> that the caller swallowed instead of raising.
	/// </summary>
	/// <param name="exception">The failure the caller caught (<see cref="DeviceSession.NoteOperationFailure"/>).</param>
	/// <remarks>
	/// A failure that leaves the operation is reported to the session by the Core client itself. A failure that the operation catches and turns into a
	/// result (a rejected configuration line that is returned, a rollback that timed out and is reported next to the original failure) is not, and the client
	/// would then see a normal completion and close the session gracefully: it writes the logout and waits for a prompt that a command that is still running
	/// does not print. Reporting the failure makes the session skip that wait unless Core declared this very exception harmless (a rejected line after the
	/// session left configuration mode), which it decides by instance, so the caller reports the exception it caught, as it caught it, before it runs anything else.
	/// </remarks>
	void NoteOperationFailure(Exception exception);

	/// <summary>
	/// Sends one command.
	/// </summary>
	/// <param name="command">The command line.</param>
	/// <param name="options">Optional command options.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The command result.</returns>
	Task<CommandResult> SendCommandAsync(string command, CommandOptions? options, CancellationToken cancellationToken);

	/// <summary>
	/// Sends configuration lines.
	/// </summary>
	/// <param name="commands">The configuration lines.</param>
	/// <param name="options">Optional configuration options.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The configuration result.</returns>
	Task<ConfigResult> SendConfigAsync(IReadOnlyList<string> commands, ConfigOptions? options, CancellationToken cancellationToken);

}
