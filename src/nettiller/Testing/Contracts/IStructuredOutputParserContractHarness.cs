// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IStructuredOutputParser"/> supplies to <see cref="StructuredOutputParserContractScenarios"/>: the parser, a call it can parse, and a call it cannot.
/// </summary>
/// <remarks>
/// The scenarios test the parser side of the chain seam only. How the chain orders parsers, falls through, bounds a call and reports a reason is the chain's own behaviour, which has its own tests.
/// </remarks>
public interface IStructuredOutputParserContractHarness : IAsyncDisposable
{
	/// <summary>Gets the parser under test, as the package registers it.</summary>
	/// <value>The parser; it is shared by all calls of the scenario.</value>
	IStructuredOutputParser Parser { get; }

	/// <summary>Gets whether the parser is meant to be asked with, or after, the adapter of the host's CLI parser.</summary>
	/// <value>
	/// <see langword="false"/> by default: a parser of a pack ranks ahead of the CLI adapter, so its priority is below <see cref="StructuredParserPriorities.CLI_ADAPTER"/>. <see langword="true"/> for the parser that
	/// holds that slot on purpose (the adapter itself), or for one that is meant to be a last resort after the host's own CLI parser. The scenario <c>Priority_IsInADocumentedBandAndStable</c> reads it.
	/// </value>
	bool RanksWithTheCliAdapter => false;

	/// <summary>Gets a call whose output the parser parses into a document.</summary>
	/// <value>A sample for which <see cref="IStructuredOutputParser.TryParse"/> answers <see cref="StructuredParseStatus.Parsed"/>.</value>
	StructuredParserContractSample Covered { get; }

	/// <summary>Gets a call that the parser does not cover, or whose output it cannot process.</summary>
	/// <value>A sample for which <see cref="IStructuredOutputParser.TryParse"/> answers <see cref="StructuredParseStatus.NotFound"/> or <see cref="StructuredParseStatus.Failed"/>.</value>
	StructuredParserContractSample Uncovered { get; }
}
