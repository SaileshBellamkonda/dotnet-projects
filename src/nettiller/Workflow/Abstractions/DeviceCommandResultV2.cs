// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the result of running a single command on a network device.
/// </summary>
/// <param name="Command">The command line that was run.</param>
/// <param name="Output">The raw output, or <see langword="null"/> if suppressed by the request's options.</param>
/// <param name="Prompt">The device prompt observed for the command, or <see langword="null"/> if not determined.</param>
/// <param name="OutputTruncated"><see langword="true"/> if <see cref="Output"/> was truncated to the configured maximum length.</param>
/// <param name="Parsed">The parsed records when parsing was requested and succeeded; otherwise <see langword="null"/>.</param>
/// <param name="ErrorCode">A <see cref="DeviceErrorCodes"/> value when the command failed and the failure is reported in the result rather than raised; otherwise <see langword="null"/>.</param>
/// <param name="Error">A short diagnostic message accompanying <paramref name="ErrorCode"/>, or <see langword="null"/>.</param>
/// <param name="Duration">The wall-clock time the command took.</param>
/// <remarks>
/// A <see langword="null"/> <see cref="ErrorCode"/> means the command completed without a detected failure. Output has
/// been scrubbed of the worker's configured secrets before it is returned. <see cref="Output"/> and <see cref="Parsed"/> are
/// bounded by the worker's limits (<see cref="OutputTruncated"/> and <see cref="ParsedTruncated"/> say when a limit cut them), so a
/// consumer must not judge a pattern's absence from a truncated output.
/// </remarks>
/// <seealso cref="DeviceCommandRequestV2"/>
public sealed record DeviceCommandResultV2(
	string Command,
	string? Output = null,
	string? Prompt = null,
	bool OutputTruncated = false,
	IReadOnlyList<DeviceParsedRecordV2>? Parsed = null,
	string? ErrorCode = null,
	string? Error = null,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Gets or sets whether <see cref="Parsed"/> holds fewer records than the output produced.
	/// </summary>
	/// <value>
	/// <see langword="true"/> when the worker cut the parsed records off at its record-count or size limit (the last kept record is
	/// complete; later records are dropped); <see langword="false"/> otherwise, and for a worker that predates this member.
	/// </value>
	/// <remarks>The limits are the worker's <c>MaxParsedRecords</c> and <c>MaxParsedLength</c>; they apply to one step invocation, so every command of a batch shares them.</remarks>
	public bool ParsedTruncated { get; init; }

	/// <summary>
	/// Gets or sets the category of the failure that <see cref="ErrorCode"/> reports, when it is a device failure of the library.
	/// </summary>
	/// <value>
	/// The category, read from the data of the exception that the library raised. <see langword="null"/> when there is no failure, and when the failure did not come from the library (see <see cref="DeviceFailureKind"/>):
	/// a command whose output matched the request's error pattern, or a parse that did not succeed. It is never derived from the message text.
	/// </value>
	/// <remarks>
	/// A worker that raises a failure of the library instead of returning it (the NetTiller worker does for a command that could not be sent or read) reports the category in the failure's code
	/// (<see cref="DeviceErrorCodes"/>), so a result of that worker carries <see langword="null"/> here.
	/// </remarks>
	public DeviceFailureKind? FailureKind { get; init; }

	/// <summary>
	/// Gets or sets whether repeating the operation can succeed, when <see cref="ErrorCode"/> reports a failure.
	/// </summary>
	/// <value>
	/// <see langword="true"/> for a transient failure (a dropped connection, a busy device, a timeout), <see langword="false"/> for a deterministic or dangerous one (rejected credentials, a rejected line, output over
	/// the limit). For a failure of the library it is the library's own classification; for the others it follows <see cref="NetTillerFailure.IsNonRetriableCode(string?)"/>. <see langword="null"/> when there is no failure.
	/// Retriable does not mean safe to repeat for a change of configuration: check the rollback outcome and the partial flag of the failure first.
	/// </value>
	public bool? IsRetriable { get; init; }

	/// <summary>
	/// Determines whether the command completed without a detected failure.
	/// </summary>
	/// <returns><see langword="true"/> if <see cref="ErrorCode"/> is <see langword="null"/>; otherwise, <see langword="false"/>.</returns>
	public bool IsSuccess() => ErrorCode is null;
}
