// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to run a sequence of commands on a network device.
/// </summary>
/// <param name="Commands">The command lines to run, in order.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The commands run in order over a single prepared device session. They are intended for read-only and operational
/// commands; use <see cref="DeviceConfigRequestV2"/> to change configuration, because it manages configuration mode.
/// </para>
/// <para>
/// Every element of <see cref="Commands"/> is persisted verbatim in the DTFx orchestration history. Never
/// interpolate a secret into a command.
/// </para>
/// </remarks>
/// <seealso cref="DeviceCommandBatchResultV2"/>
public sealed record DeviceCommandBatchRequestV2(IReadOnlyList<string> Commands, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets flags controlling parsing, output capture, and failure behavior, applied to every command.
	/// </summary>
	/// <value>A <see cref="DeviceCommandOptions"/> value. Defaults to <see cref="DeviceCommandOptions.None"/>.</value>
	public DeviceCommandOptions Options { get; init; } = DeviceCommandOptions.None;

	/// <summary>
	/// Gets or sets the maximum time to wait for each command's output.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> to use the worker's configured read timeout. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <remarks>A negative value (which includes <see cref="Timeout.InfiniteTimeSpan"/>) is rejected before a session is opened, with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried).</remarks>
	public TimeSpan? ReadTimeout { get; init; }

	/// <summary>
	/// Gets or sets a regular expression that marks a command as rejected when it matches that command's output.
	/// </summary>
	/// <value>A regular expression, or <see langword="null"/> to disable rejection detection.</value>
	public string? ErrorPattern { get; init; }

	/// <summary>
	/// Gets or sets whether the sequence stops after the first failed command.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to stop before running any further command once one fails; <see langword="false"/> to run
	/// every command and report each failure in its result. Defaults to <see langword="true"/> (fail-fast).
	/// </value>
	/// <remarks>
	/// Only failures that are reported in a command's result (a rejected command or a parse failure) are affected by this
	/// flag. A command that cannot run at all (authentication, connection loss, or a timeout) fails the whole activity with
	/// its <c>[NT:Code]</c> reason regardless of this flag.
	/// </remarks>
	public bool StopOnError { get; init; } = true;

	/// <summary>
	/// Gets or sets what the caller declares about the commands, which decides only whether a failure after it was sent can be retried.
	/// </summary>
	/// <value><see cref="DeviceCommandIntent.MayChange"/> by default.</value>
	/// <remarks>
	/// With <see cref="DeviceCommandIntent.MayChange"/> a read that timed out, a lost connection or prompt, a read that failed or a parse that the parser reports as failed, after a command was sent, is not retriable. Neither are the activity's own time limit and a timeout that is not the library's
	/// (<see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/>) and a failure that nothing classifies (<see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/>), whether or not a command had been sent by then. A failure that the library says can be repeated, a connection that is too slow for example, stays retriable.
	/// With <see cref="DeviceCommandIntent.ReadOnly"/> such a failure keeps its retriable code, so a retry policy can run the activity again. It is never inferred from the command text, and governance does not read it.
	/// </remarks>
	public DeviceCommandIntent Intent { get; init; }
}
