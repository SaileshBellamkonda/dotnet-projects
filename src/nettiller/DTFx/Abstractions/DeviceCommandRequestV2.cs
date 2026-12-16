// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents a request to run a single command on a network device.
/// </summary>
/// <param name="Command">The command line to run, for example <c>show version</c>.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// The command runs in a prepared interactive session (paging disabled, prompt discovered), not in a raw exec channel,
/// so device-specific prompts and modes are handled for the caller. The account and credentials come from the worker's
/// configured options for the registration's service key; see <see cref="DeviceConnectionOverrideV2"/>.
/// </para>
/// <para>
/// <see cref="Command"/> is persisted verbatim in the DTFx orchestration history. Never interpolate a secret into the
/// command text.
/// </para>
/// </remarks>
/// <seealso cref="DeviceCommandResultV2"/>
/// <seealso cref="DeviceCommandOptions"/>
public sealed record DeviceCommandRequestV2(string Command, DeviceConnectionOverrideV2? Connection = null) : BaseInput
{
	/// <summary>
	/// Gets or sets flags controlling parsing, output capture, and failure behavior.
	/// </summary>
	/// <value>A <see cref="DeviceCommandOptions"/> value. Defaults to <see cref="DeviceCommandOptions.None"/>.</value>
	public DeviceCommandOptions Options { get; init; } = DeviceCommandOptions.None;

	/// <summary>
	/// Gets or sets the maximum time to wait for the command's output.
	/// </summary>
	/// <value>A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> to use the worker's configured read timeout. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <remarks>A negative value (which includes <see cref="Timeout.InfiniteTimeSpan"/>) is rejected before a session is opened, with <see cref="DeviceErrorCodes.UNSUPPORTED"/> (<c>[NT:Unsupported]</c>, never retried).</remarks>
	public TimeSpan? ReadTimeout { get; init; }

	/// <summary>
	/// Gets or sets a regular expression that ends the read instead of the device prompt.
	/// </summary>
	/// <value>A regular expression, or <see langword="null"/> to read until the device prompt.</value>
	public string? ExpectPattern { get; init; }

	/// <summary>
	/// Gets or sets a regular expression that marks the command as rejected when it matches the output.
	/// </summary>
	/// <value>
	/// A regular expression evaluated with <c>RegexOptions.Multiline</c> against the raw output, or <see langword="null"/> to
	/// disable rejection detection. A match yields <see cref="DeviceErrorCodes.COMMAND_REJECTED"/>.
	/// </value>
	public string? ErrorPattern { get; init; }

	/// <summary>
	/// Gets or sets the name of the parse template to use with <see cref="DeviceCommandOptions.ParseOutput"/>.
	/// </summary>
	/// <value>A template name, or <see langword="null"/> to select the template from the device type and command.</value>
	public string? TemplateName { get; init; }

	/// <summary>
	/// Gets or sets what the caller declares about the command, which decides only whether a failure after it was sent can be retried.
	/// </summary>
	/// <value><see cref="DeviceCommandIntent.MayChange"/> by default.</value>
	/// <remarks>
	/// With <see cref="DeviceCommandIntent.MayChange"/> a read that timed out, a lost connection or prompt, a read that failed or a parse that the parser reports as failed, after a command was sent, is not retriable. Neither are the activity's own time limit and a timeout that is not the library's
	/// (<see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/>) and a failure that nothing classifies (<see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/>), whether or not a command had been sent by then. A failure that the library says can be repeated, a connection that is too slow for example, stays retriable.
	/// With <see cref="DeviceCommandIntent.ReadOnly"/> such a failure keeps its retriable code, so a retry policy can run the activity again. It is never inferred from the command text, and governance does not read it.
	/// </remarks>
	public DeviceCommandIntent Intent { get; init; }
}
