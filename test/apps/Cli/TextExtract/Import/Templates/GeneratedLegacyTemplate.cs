// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// A legacy template generated from the grammar of section 3.1 of docs/dev/textextract/converter-spec.md, with what the importer must preserve of it.
/// </summary>
/// <param name="Legacy">The legacy text, lines ended by LF, with a final LF.</param>
/// <param name="Fields">The fields the values must become, in declaration order.</param>
/// <param name="StateNames">The names of the states the engine must find, in declaration order: the ordinary states of the source.</param>
/// <param name="HasEof">Whether the source declares an EOF state.</param>
/// <param name="RuleCount">The number of rules in all ordinary states.</param>
/// <param name="Comments">The comment lines the output must hold, in order: column 1 stays, any indentation becomes two spaces.</param>
/// <param name="LegacyLineCount">The number of lines of the legacy text.</param>
/// <param name="EndHeaderCount">The number of End headers, which give no output line.</param>
internal sealed record GeneratedLegacyTemplate(
	string Legacy,
	IReadOnlyList<ExpectedField> Fields,
	IReadOnlyList<string> StateNames,
	bool HasEof,
	int RuleCount,
	IReadOnlyList<string> Comments,
	int LegacyLineCount,
	int EndHeaderCount);
