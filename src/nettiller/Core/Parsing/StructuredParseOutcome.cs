// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The outcome of <see cref="IStructuredOutputParser.TryParse"/> and of <see cref="StructuredOutputParserChain.TryParse"/>: a document, or a reason without text from the device.
/// </summary>
/// <remarks>
/// <para>
/// An immutable record. <see cref="Status"/> tells which case applies; <see cref="Node"/> is set exactly when the status is <see cref="StructuredParseStatus.Parsed"/>. A failure is data: it has a
/// <see cref="Reason"/> and the fixed <see cref="Message"/> of that reason, and never the output, a line of it, the command, or an exception of the parser. A parser creates its
/// outcomes with <see cref="Parsed"/>, <see cref="NotFound"/> and <see cref="Failed"/>; the chain adds the reasons that only it can give.
/// </para>
/// </remarks>
public sealed record StructuredParseOutcome
{
	private StructuredParseOutcome(StructuredParseStatus status, JsonNode? node, StructuredParseReason reason)
	{
		Status = status;
		Node = node;
		Reason = reason;
	}

	/// <summary>Gets the result category.</summary>
	/// <value>The category.</value>
	public StructuredParseStatus Status { get; }

	/// <summary>Gets the document when <see cref="Status"/> is <see cref="StructuredParseStatus.Parsed"/>.</summary>
	/// <value>The document, or <see langword="null"/> for any other status.</value>
	public JsonNode? Node { get; }

	/// <summary>Gets why no document was produced.</summary>
	/// <value>The reason; <see cref="StructuredParseReason.None"/> when the output was parsed.</value>
	public StructuredParseReason Reason { get; }

	/// <summary>Gets the fixed sentence that describes <see cref="Reason"/>.</summary>
	/// <value>The sentence, or <see langword="null"/> when the output was parsed. It is the same text for every outcome with the same reason.</value>
	public string? Message => Reason switch
	{
		StructuredParseReason.None => null,
		StructuredParseReason.NoParser => "No structured output parser is registered.",
		StructuredParseReason.NoMatch => "No structured output parser covers the platform and command.",
		StructuredParseReason.ParserFailed => "A structured output parser could not process the output.",
		StructuredParseReason.ParserThrew => "A structured output parser failed with an error.",
		StructuredParseReason.InputTooLarge => "The output is larger than the structured output parsers accept.",
		StructuredParseReason.TimedOut => "The structured output parsers used more time than allowed.",
		_ => "The output could not be parsed.",
	};

	/// <summary>Creates the outcome of an output that was parsed.</summary>
	/// <param name="node">The document.</param>
	/// <returns>The outcome.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="node"/> is <see langword="null"/>.</exception>
	public static StructuredParseOutcome Parsed(JsonNode node)
	{
		ArgumentNullException.ThrowIfNull(node);

		return new StructuredParseOutcome(StructuredParseStatus.Parsed, node, StructuredParseReason.None);
	}

	/// <summary>Creates the outcome of a platform and command that the parser does not cover.</summary>
	/// <returns>The outcome, with the reason <see cref="StructuredParseReason.NoMatch"/>.</returns>
	public static StructuredParseOutcome NotFound() => new(StructuredParseStatus.NotFound, null, StructuredParseReason.NoMatch);

	/// <summary>Creates the outcome of a platform and command that the parser covers but could not process.</summary>
	/// <returns>The outcome, with the reason <see cref="StructuredParseReason.ParserFailed"/>.</returns>
	public static StructuredParseOutcome Failed() => new(StructuredParseStatus.Failed, null, StructuredParseReason.ParserFailed);

	/// <summary>Creates an outcome without a document, for a reason the chain decides.</summary>
	/// <param name="status">The category; <see cref="StructuredParseStatus.NotFound"/> or <see cref="StructuredParseStatus.Failed"/>.</param>
	/// <param name="reason">The reason.</param>
	/// <returns>The outcome.</returns>
	internal static StructuredParseOutcome Without(StructuredParseStatus status, StructuredParseReason reason) => new(status, null, reason);
}
