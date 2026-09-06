// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Converts raw CLI output into a structured document; the contract of the parsers that a <see cref="StructuredOutputParserChain"/> asks in turn.
/// </summary>
/// <remarks>
/// <para>
/// A parser is registered as a singleton (<see cref="NetTillerStructuredParserBuilderExtensions.AddStructuredOutputParser{T}"/>), so an implementation must be safe for concurrent calls. The chain asks the
/// parsers in ascending <see cref="Priority"/> (see <see cref="StructuredParserPriorities"/>), goes on to the next parser on <see cref="StructuredParseStatus.NotFound"/> and
/// <see cref="StructuredParseStatus.Failed"/>, and returns the first document.
/// </para>
/// <para>
/// A parser reports a problem in the outcome and does not throw for an output it cannot parse or a command it does not cover. The outcome has no free text: a parser cannot put a line of the output into
/// it. The chain treats an exception as <see cref="StructuredParseReason.ParserThrew"/> and does not keep it. An implementation that does long work observes <c>cancellationToken</c>, which the chain
/// cancels when the time allowed for all parsers is used up.
/// </para>
/// </remarks>
public interface IStructuredOutputParser
{
	/// <summary>Gets the name of the parser, for diagnostics.</summary>
	/// <value>A short, stable, non-blank name. It is not used to pick a parser.</value>
	string Name { get; }

	/// <summary>Gets the position of the parser in the chain.</summary>
	/// <value>The priority; the lowest value is asked first, and parsers of equal priority are asked in registration order. See <see cref="StructuredParserPriorities"/>.</value>
	int Priority { get; }

	/// <summary>Attempts to parse <paramref name="rawOutput"/>.</summary>
	/// <param name="platform">The template platform name derived from the device type (for example <c>cisco_ios</c>).</param>
	/// <param name="command">The command whose output is parsed.</param>
	/// <param name="rawOutput">The sanitized output.</param>
	/// <param name="hostname">The device host name for hostname-scoped templates, or <see langword="null"/>.</param>
	/// <param name="templateName">An explicit template name, or <see langword="null"/> to look one up.</param>
	/// <param name="cancellationToken">A token to observe while parsing.</param>
	/// <returns>The outcome; never <see langword="null"/>, and never an exception for a command that is not covered or an output that cannot be parsed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/>, <paramref name="command"/> or <paramref name="rawOutput"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default);
}
