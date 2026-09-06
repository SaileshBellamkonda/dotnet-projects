// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Converts raw CLI output into structured records; implementations are swappable (default: TextExtract over the bundled templates).
/// </summary>
/// <remarks>
/// <para>
/// The parser is registered as a singleton (<see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/>, or the default TextExtract implementation over the bundled templates), so an
/// implementation must be safe for concurrent calls. A session calls it after a command when <see cref="CommandOptions.ParseOutput"/> is set, and the workflow command
/// steps call it for parsed results.
/// </para>
/// <para>
/// A missing template or a parsing problem is reported in the <see cref="ParseOutcome"/> instead of thrown. The session decides what a failure means: it returns the raw
/// output with <see cref="CommandResult.ParseError"/> set, or throws a <see cref="DeviceReadException"/> when <see cref="CommandOptions.ThrowOnParseError"/> is set.
/// Because the error text of a template failure can quote a line of the output, it is kept in <see cref="CommandResult.ParseError"/> and never placed in an exception
/// message.
/// </para>
/// <para>
/// Parsing is synchronous, so the token of the caller is how it is stopped. A session hands in the token of the command, a workflow step and a Durable Task activity the token of their own operation, and the structured chain
/// the token that its time limit cancels; the callers also observe it before they ask for a further platform. An implementation that observes it throws <see cref="OperationCanceledException"/> and never reports a cancellation
/// as a <see cref="ParseStatus.Failed"/> outcome.
/// </para>
/// <para>
/// A device type can have more than one template platform (<see cref="DeviceDriver.GetTemplatePlatforms(string)"/>: <c>cisco_xe</c> is followed by <c>cisco_ios</c>, <c>huawei_vrpv8</c> by <c>huawei_vrp</c>). The callers
/// ask the parser for them one after the other, with the same command and output, until one answer holds records, so an implementation sees up to one call per platform; it looks the platform up as it is
/// written and needs no knowledge of fallbacks. A template named by the caller is asked for alone.
/// </para>
/// </remarks>
public interface ICliOutputParser
{
	/// <summary>Attempts to parse <paramref name="rawOutput"/>.</summary>
	/// <param name="platform">The template platform name derived from the device type (for example <c>cisco_ios</c>).</param>
	/// <param name="command">The command whose output is parsed.</param>
	/// <param name="rawOutput">The sanitized output.</param>
	/// <param name="hostname">The device host name for hostname-scoped templates, or <see langword="null"/>.</param>
	/// <param name="templateName">An explicit template name, or <see langword="null"/> to look one up.</param>
	/// <param name="cancellationToken">A token to observe while parsing; an implementation whose work cannot be stopped may ignore it.</param>
	/// <returns>The parse outcome; never throws for a missing template.</returns>
	/// <exception cref="OperationCanceledException">The implementation observed that <paramref name="cancellationToken"/> was cancelled.</exception>
	ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default);
}
