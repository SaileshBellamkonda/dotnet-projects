// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The result category of an attempt to parse CLI output into a structured document.
/// </summary>
/// <remarks>
/// <para>
/// Like <see cref="ParseStatus"/>, but for the <see cref="IStructuredOutputParser"/> chain: <see cref="NotFound"/> is an expected result (a command that no parser covers), not an error, and the chain
/// goes on to the next parser on <see cref="NotFound"/> and on <see cref="Failed"/>.
/// </para>
/// </remarks>
public enum StructuredParseStatus
{
	/// <summary>The output was parsed; <see cref="StructuredParseOutcome.Node"/> holds the document.</summary>
	Parsed = 0,

	/// <summary>The parser does not cover the platform and command (or no parser is registered at all).</summary>
	NotFound = 1,

	/// <summary>A parser covers the platform and command but did not produce a document, or the chain stopped before it could.</summary>
	Failed = 2,
}
