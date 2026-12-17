// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Describes the commands a run orchestration sends to a device and how they are executed.
/// </summary>
/// <param name="Commands">The command lines to run, in order, over a single device session.</param>
/// <remarks>
/// <para>
/// The commands are read-only or operational commands; use a <see cref="ConfigChangeV2"/> to change configuration.
/// A run does not tell the two apart by their text: <see cref="Intent"/> declares that they only read.
/// Every command is persisted verbatim in the DTFx orchestration history, so never interpolate a secret into a command.
/// </para>
/// </remarks>
public sealed record CommandRunSpecV2(IReadOnlyList<string> Commands)
{
	/// <summary>
	/// Gets or sets flags controlling parsing, output capture, and failure behavior, applied to every command.
	/// </summary>
	/// <value>A <see cref="DeviceCommandOptions"/> value. Defaults to <see cref="DeviceCommandOptions.None"/>.</value>
	public DeviceCommandOptions Options { get; init; } = DeviceCommandOptions.None;

	/// <summary>
	/// Gets or sets the maximum time to wait for each command's output.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/> of at most <see cref="NetTillerDTFxConstants.MAX_DEVICE_TIMEOUT_MILLISECONDS"/> milliseconds, or <see langword="null"/> to use the worker's configured read timeout. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <remarks>A negative value (which includes <see cref="Timeout.InfiniteTimeSpan"/>) is rejected: the run orchestrations refuse it before any activity is scheduled, and the command activities refuse it as well with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried).</remarks>
	public TimeSpan? ReadTimeout { get; init; }

	/// <summary>
	/// Gets or sets a regular expression that marks a command as rejected when it matches that command's output.
	/// </summary>
	/// <value>A regular expression, or <see langword="null"/> to disable rejection detection.</value>
	public string? ErrorPattern { get; init; }

	/// <summary>
	/// Gets or sets whether the sequence stops after the first failed command.
	/// </summary>
	/// <value><see langword="true"/> to stop at the first failed command. Defaults to <see langword="true"/>.</value>
	public bool StopOnError { get; init; } = true;

	/// <summary>
	/// Gets or sets what the caller declares about the commands, which decides only whether a failure after a command was sent can be retried.
	/// </summary>
	/// <value><see cref="DeviceCommandIntent.MayChange"/> by default.</value>
	/// <remarks>
	/// <para>
	/// With <see cref="DeviceCommandIntent.MayChange"/> a read that timed out or a connection that was lost after a command was sent, a parse that failed and was raised, the time limit of the activity and a failure that nothing classifies are not retried. With <see cref="DeviceCommandIntent.ReadOnly"/> such a failure keeps its retriable code, so the run sends the
	/// whole command list again, within the attempts of its retry policy, and the device fails (<see cref="DeviceOutcome.Failed"/>) when no attempt gets a complete reply. Declare it only when every command of the list only reads. A failure that the library says can be repeated, one from before anything was sent for example,
	/// is retried whatever this declares.
	/// </para>
	/// <para>
	/// It is never inferred from the command text, and governance does not read it: a command that is refused is refused whatever this declares. It is persisted with the run input, and an input without it loads as <see cref="DeviceCommandIntent.MayChange"/>.
	/// </para>
	/// </remarks>
	public DeviceCommandIntent Intent { get; init; }
}
