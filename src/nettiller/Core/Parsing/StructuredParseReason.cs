// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Why a structured parse did not produce a document.
/// </summary>
/// <remarks>
/// <para>
/// The reason is the whole of the explanation: <see cref="StructuredParseOutcome"/> carries no free text, because the explanation of a parser failure would be tempted to quote the line of
/// the device output it choked on, and that output can hold secrets. <see cref="StructuredParseOutcome.Message"/> is a fixed sentence per reason.
/// </para>
/// </remarks>
public enum StructuredParseReason
{
	/// <summary>The output was parsed; there is nothing to explain.</summary>
	None = 0,

	/// <summary>No parser is registered, not even the adapter of an <see cref="ICliOutputParser"/>.</summary>
	NoParser = 1,

	/// <summary>Parsers are registered, and none of them covers the platform and command.</summary>
	NoMatch = 2,

	/// <summary>A parser covers the platform and command but could not process the output, or found nothing in it.</summary>
	ParserFailed = 3,

	/// <summary>A parser threw an exception; the exception is not part of the outcome.</summary>
	ParserThrew = 4,

	/// <summary>The output is longer than <see cref="StructuredParseLimits.MaxInputLength"/>, so no parser was asked.</summary>
	InputTooLarge = 5,

	/// <summary>The parsers used more than <see cref="StructuredParseLimits.Timeout"/> in all.</summary>
	TimedOut = 6,
}
