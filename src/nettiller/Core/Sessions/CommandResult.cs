// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The outcome of sending one command.
/// </summary>
/// <remarks>
/// <para>
/// Returned by the command methods of <see cref="DeviceSession"/> (<see cref="INetTillerClient.SendCommandsAsync"/> returns one per command). <see cref="Output"/> is
/// sanitized: line feeds are normalized, ANSI escape codes are removed when that is enabled, and the command echo and the trailing prompt are removed according to
/// <see cref="CommandOptions.StripCommandEcho"/> and <see cref="CommandOptions.StripPrompt"/>.
/// </para>
/// <para>
/// The output is device output and can contain secrets. NetTiller keeps it out of exception messages, so what a caller logs or persists from it is the caller's decision.
/// <see cref="Parsed"/> holds the records when <see cref="CommandOptions.ParseOutput"/> was set and parsing succeeded; <see cref="ParseError"/> says why it did not,
/// unless <see cref="CommandOptions.ThrowOnParseError"/> made the session throw instead.
/// </para>
/// <para>
/// A reply that the device answers with an error text is not an exception: the device accepted the line and said no. A caller that knows such texts lists them in
/// <see cref="CommandOptions.FailedWhenContains"/>, and a reply that contains one of them comes back with <see cref="Failed"/> set and the text that matched in
/// <see cref="FailureMatch"/>. The comparison is ordinal (case matters) and runs on the reply after the echo and the prompt were removed as the options say, and before <see cref="NetTillerOptions.RedactCommandOutput"/> masks anything: with that
/// on, <see cref="Output"/> can show <see cref="ConfigRedactor.MASK"/> where the text that matched was. The echo of a command whose own text holds a listed word does not fail it unless <see cref="CommandOptions.StripCommandEcho"/> is off. The parser does not run on a failed reply, so
/// <see cref="Parsed"/> and <see cref="ParseError"/> are <see langword="null"/> and <see cref="CommandOptions.ThrowOnParseError"/> does not throw for it.
/// <see cref="StartedAt"/> and <see cref="FinishedAt"/> are read from the <see cref="TimeProvider"/> of the session, and <see cref="Duration"/> is measured with its timestamps.
/// </para>
/// </remarks>
public sealed record CommandResult
{
	/// <summary>Gets the command that was sent.</summary>
	/// <value>The command text.</value>
	public required string Command { get; init; }

	/// <summary>Gets the sanitized output.</summary>
	/// <value>The output text.</value>
	public required string Output { get; init; }

	/// <summary>Gets the device prompt observed for the command.</summary>
	/// <value>The prompt, or <see langword="null"/> when not determined.</value>
	public string? Prompt { get; init; }

	/// <summary>Gets the wall-clock time the command took.</summary>
	/// <value>A <see cref="TimeSpan"/>.</value>
	public TimeSpan Duration { get; init; }

	/// <summary>Gets when the command started.</summary>
	/// <value>The UTC time, read from the <see cref="TimeProvider"/> of the session when the command began (before the prompt was looked for and the command written).</value>
	public DateTimeOffset StartedAt { get; init; }

	/// <summary>Gets when the command finished.</summary>
	/// <value>The UTC time, read from the <see cref="TimeProvider"/> of the session when the reply was complete and cleaned.</value>
	public DateTimeOffset FinishedAt { get; init; }

	/// <summary>Gets whether the reply held one of the texts of <see cref="CommandOptions.FailedWhenContains"/>.</summary>
	/// <value><see langword="true"/> when the reply, before any redaction, contains one of those texts; <see langword="false"/> when none matched or none was set.</value>
	public bool Failed { get; init; }

	/// <summary>Gets the text of <see cref="CommandOptions.FailedWhenContains"/> that made the result <see cref="Failed"/>.</summary>
	/// <value>The first text of the list, in list order, that the reply contains before any redaction, or <see langword="null"/> when the result did not fail.</value>
	public string? FailureMatch { get; init; }

	/// <summary>Gets the parsed records when parsing was requested and succeeded.</summary>
	/// <value>The records, or <see langword="null"/>.</value>
	public IReadOnlyList<ParsedRecord>? Parsed { get; init; }

	/// <summary>Gets why parsing failed when it was requested but did not succeed.</summary>
	/// <value>A message, or <see langword="null"/>.</value>
	public string? ParseError { get; init; }

	/// <summary>Gets whether the command was planned and not sent.</summary>
	/// <value><see langword="true"/> when <see cref="CommandOptions.DryRun"/> was set: nothing was written, <see cref="Output"/> is empty and <see cref="PlannedText"/> holds the text that a real send would have written; <see langword="false"/> otherwise.</value>
	public bool IsDryRun { get; init; }

	/// <summary>Gets the text that a real send of the command would have written.</summary>
	/// <value>
	/// For a dry run, the command as the write gate was asked about it: without the white space at its end while <see cref="CommandOptions.AppendEnter"/> is on, as it was passed while it is off, in both cases without the line
	/// terminator. <see langword="null"/> when the command was sent.
	/// </value>
	public string? PlannedText { get; init; }
}
