// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The reading vectors of Appendix E.1 (reading a template) and E.2 (error recovery) of the specification, one entry per
/// vector, in document order. Transcribed mechanically from the specification text, except that a message which names the versions of the reader is not
/// listed here (<c>E.TX0003.c</c>): the message of the header is pinned for the engine that reads versions 1 and 2 by the vector <c>E.VERSION-7</c> of
/// <see cref="FormatVersion2"/>, which has the same text. The vectors of E.3 onwards need the extraction runner,
/// the template sets, the catalogs or the importer and are covered elsewhere. The vectors of format version 2 are in the second part of this class,
/// which is kept apart from <see cref="All"/>: <see cref="FormatVersion2"/> lists the vectors that need an engine which reads version 2 and
/// <see cref="VersionOnePins"/> those that pin version 1 and hold before and after.
/// </summary>
internal static partial class ReadingVectorCatalog
{
	/// <summary>Returns every reading vector, in document order.</summary>
	/// <returns>The vectors.</returns>
	internal static IReadOnlyList<ReadingVector> All()
	{
		return
		[
			new(
				"E.TX0001",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0001 1:1"],
				Limited(TemplateLimits.Default with { MaxTemplateChars = 20 }),
				null),
			new(
				"E.TX0002.a",
				Lines("field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0002 1:1"],
				null,
				null),
			new(
				"E.TX0002.b",
				"",
				["TX0002 1:1", "TX0109 1:1", "TX0204 1:1"],
				null,
				null),
			new(
				"E.TX0002.c",
				Lines("field OK `y`", "textextract 1", "state S", "  match `{{OK}}`"),
				["TX0002 1:1"],
				null,
				null),
			new(
				"E.TX0003.a",
				Lines("textextract 4", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				null),
			new(
				"E.TX0003.b",
				Lines("textextract", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:12"],
				null,
				null),
			new(
				"E.TX0003.c",
				Lines("textextract `1`", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				null),
			new(
				"E.TX0004",
				Lines("textextract 1", "field OK `y`", "field A = `x`", "state S", "  match `{{OK}}`"),
				["TX0004 3:9"],
				null,
				null),
			new(
				"E.TX0004.b",
				Lines("textextract 1", "field OK `y`", "field A `\uD83D\uDE00` =", "state S", "  match `{{OK}}`"),
				["TX0004 3:14"],
				null,
				["Unexpected character '=' (U+003D); patterns go in backticks and strings in double quotes."]),
			new(
				"E.TX0004.c",
				Lines("textextract 1", "field OK `y`", "field \uD83D\uDE00 `x`", "state S", "  match `{{OK}}`"),
				["TX0004 3:7"],
				null,
				["Unexpected character '\uD83D\uDE00' (U+1F600); patterns go in backticks and strings in double quotes."]),
			new(
				"E.TX0004.d",
				Lines("textextract 1", "field OK `y`", "field A \u0000 `x`", "state S", "  match `{{OK}}`"),
				["TX0004 3:9"],
				null,
				["Unexpected character '?' (U+0000); patterns go in backticks and strings in double quotes."]),
			new(
				"E.TX0005",
				Lines("textextract 1", "field OK `y`", "field A `x\u0000y`", "state S", "  match `{{OK}}`"),
				["TX0005 3:11"],
				null,
				null),
			new(
				"E.TX0005.b",
				Lines("textextract 1", "field OK `y`", "field A `x\u0000", "state S", "  match `{{OK}}`"),
				["TX0005 3:11"],
				null,
				null),
			new(
				"E.TX0006",
				Lines("textextract 1", "field OK `y`", "field A `x", "state S", "  match `{{OK}}`"),
				["TX0006 3:9"],
				null,
				null),
			new(
				"E.TX0007",
				Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"None", "state S", "  match `{{OK}}`"),
				["TX0007 3:33"],
				null,
				null),
			new(
				"E.TX0008",
				Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\\nb\"", "state S", "  match `{{OK}}`"),
				["TX0008 3:35"],
				null,
				null),
			new(
				"E.TX0008.b",
				Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\\nb", "state S", "  match `{{OK}}`"),
				["TX0008 3:35"],
				null,
				null),
			new(
				"E.TX0009",
				Lines("textextract 1", "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0009 2:1"],
				null,
				null),
			new(
				"E.TX0010",
				Lines("textextract 1", "field OK `y`", "`x`", "state S", "  match `{{OK}}`"),
				["TX0010 3:1"],
				null,
				null),
			new(
				"E.TX0011",
				Lines("textextract 1", "field OK `y`", "feild A `x`", "state S", "  match `{{OK}}`"),
				["TX0011 3:1"],
				null,
				null),
			new(
				"E.TX0012.a",
				Lines("textextract 1", "field OK `y`", "at-end emit extra", "state S", "  match `{{OK}}`"),
				["TX0012 3:13"],
				null,
				null),
			new(
				"E.TX0012.b",
				Lines("textextract 1", "field OK `y`", "field A `x` collect \"text\"", "state S", "  match `{{OK}}{{A}}`"),
				["TX0012 3:21"],
				null,
				null),
			new(
				"E.TX0012.c",
				Lines("textextract 1", "field OK `y`", "field A `x` collect `y`", "state S", "  match `{{OK}}{{A}}`"),
				["TX0012 3:21"],
				null,
				null),
			new(
				"E.TX0012.d",
				Lines("textextract 1", "field OK `y`", "field A `x` collect, carry", "state S", "  match `{{OK}}{{A}}`"),
				["TX0012 3:20"],
				null,
				null),
			new(
				"E.TX0101",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "field B `y`"),
				["TX0101 5:1"],
				null,
				null),
			new(
				"E.TX0102",
				Lines("textextract 1", "field OK `y`", "field A", "state S", "  match `{{OK}}`"),
				["TX0102 3:1"],
				null,
				null),
			new(
				"E.TX0103",
				Lines("textextract 1", "field OK `y`", "field 1A `x`", "state S", "  match `{{OK}}`"),
				["TX0103 3:7"],
				null,
				null),
			new(
				"E.TX0103.b",
				Lines("textextract 1", "field OK `y`", "field nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn `y`", "field nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn `y`", "state S", "  match `{{OK}}{{nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn}}`"),
				["TX0103 4:7"],
				null,
				null),
			new(
				"E.TX0104",
				Lines("textextract 1", "field OK `y`", "field ok `x`", "state S", "  match `{{OK}}`"),
				["TX0104 3:7"],
				null,
				null),
			new(
				"E.TX0105",
				Lines("textextract 1", "field OK `y`", "field A `x` filldown", "state S", "  match `{{OK}}{{A}}`"),
				["TX0105 3:13"],
				null,
				null),
			new(
				"E.TX0106",
				Lines("textextract 1", "field OK `y`", "field A `x` carry carry", "state S", "  match `{{OK}}{{A}}`"),
				["TX0106 3:19"],
				null,
				null),
			new(
				"E.TX0106.b",
				Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\" placeholder \"b\"", "state S", "  match `{{OK}}{{A}}`"),
				["TX0106 3:37"],
				null,
				null),
			new(
				"E.TX0107",
				Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder", "state S", "  match `{{OK}}{{A}}`"),
				["TX0107 3:21"],
				null,
				null),
			new(
				"E.TX0107.b",
				Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder placeholder \"None\"", "state S", "  match `{{OK}}{{A}}`"),
				["TX0107 3:21"],
				null,
				null),
			new(
				"E.TX0108.a",
				Lines("textextract 1", "field OK `y`", "field A `x` backfill required", "state S", "  match `{{OK}}{{A}}`"),
				["TX0108 3:13"],
				null,
				null),
			new(
				"E.TX0108.b",
				Lines("textextract 1", "field OK `y`", "field A `x` collect backfill required key", "state S", "  match `{{OK}}{{A}}`"),
				["TX0108 3:21", "TX0108 3:21", "TX0108 3:21", "TX0108 3:39"],
				null,
				["'backfill' cannot be combined with 'collect'.", "'backfill' cannot be combined with 'required'.", "'backfill' cannot be combined with 'key'.", "'key' cannot be combined with 'collect'."]),
			new(
				"E.TX0108.c",
				Lines("textextract 1", "field OK `y`", "field A `x` placeholder \"None\"", "state S", "  match `{{OK}}{{A}}`"),
				["TX0108 3:13"],
				null,
				["'placeholder' can only be used together with 'collect'."]),
			new(
				"E.TX0109",
				Lines("textextract 1", "state S", "  match `x`"),
				["TX0109 1:1"],
				null,
				null),
			new(
				"E.TX0110",
				Lines("textextract 1", "field OK `y`", "field A `x`", "state S", "  match `{{OK}}{{A}}`"),
				["TX0110 3:1"],
				Limited(TemplateLimits.Default with { MaxFields = 1 }),
				null),
			new(
				"E.TX0111",
				Lines("textextract 1", "field OK `y`", "field emit `x`", "state S", "  match `{{OK}}`"),
				["TX0111 3:7"],
				null,
				null),
			new(
				"E.TX0112",
				Lines("textextract 1", "field OK `y`", "field A `x`", "state S", "  match `{{OK}}`"),
				["TX0112 3:7"],
				null,
				null),
			new(
				"E.TX0113",
				Lines("textextract 1", "field OK `y`", "field A ``", "state S", "  match `{{OK}}{{A}}`"),
				["TX0113 3:9"],
				null,
				null),
			new(
				"E.TX0114",
				Lines("textextract 1", "field OK `y`", "at-end keep", "state S", "  match `{{OK}}`"),
				["TX0114 3:1"],
				null,
				null),
			new(
				"E.TX0115",
				Lines("textextract 1", "field OK `y`", "at-end emit", "at-end discard", "state S", "  match `{{OK}}`"),
				["TX0115 4:1"],
				null,
				null),
			new(
				"E.TX0115.b",
				Lines("textextract 1", "field OK `y`", "at-end emit", "at-end discard extra", "state S", "  match `{{OK}}`"),
				["TX0115 4:1"],
				null,
				null),
			new(
				"E.TX0201",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state"),
				["TX0201 5:1"],
				null,
				null),
			new(
				"E.TX0202",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state Bad-Name", "  match `{{OK}}`"),
				["TX0202 5:7"],
				null,
				null),
			new(
				"E.TX0202.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn", "  match `{{OK}}`"),
				["TX0202 5:7"],
				null,
				null),
			new(
				"E.NAMES-1",
				Lines("textextract 1", "field OK `y`", "state 80211n", "  match `{{OK}}` then goto nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn", "state nnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnnn", "  match `{{OK}}`"),
				[],
				null,
				null),
			new(
				"E.TX0203",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state S", "  match `{{OK}}`"),
				["TX0203 5:7"],
				null,
				null),
			new(
				"E.TX0204",
				Lines("textextract 1", "field OK `y`"),
				["TX0204 1:1", "TX0112 2:7"],
				null,
				null),
			new(
				"E.TX0205",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state T", "  match `{{OK}}`"),
				["TX0205 5:1"],
				Limited(TemplateLimits.Default with { MaxStates = 1 }),
				null),
			new(
				"E.TX0206",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state Orphan", "  match `{{OK}}`"),
				["TX0206 5:7"],
				null,
				null),
			new(
				"E.TX0206.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state T", "  match `{{OK}}` then goto T"),
				[],
				null,
				null),
			new(
				"E.TX0210",
				Lines("textextract 1", "field OK `y`", "match `{{OK}}`", "state S", "  match `{{OK}}`"),
				["TX0210 3:1"],
				null,
				null),
			new(
				"E.TX0211",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match"),
				["TX0211 5:3"],
				null,
				null),
			new(
				"E.TX0212",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` emit"),
				["TX0212 5:18"],
				null,
				null),
			new(
				"E.TX0213.a",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then record"),
				["TX0213 5:23"],
				null,
				null),
			new(
				"E.TX0213.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then"),
				["TX0213 5:18"],
				null,
				null),
			new(
				"E.TX0213.c",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then `x`"),
				["TX0213 5:23"],
				null,
				["Unknown action '`x`'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort."]),
			new(
				"E.TX0214",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then goto"),
				["TX0214 5:23"],
				null,
				null),
			new(
				"E.TX0215.a",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then emit,"),
				["TX0215 5:27"],
				null,
				null),
			new(
				"E.TX0215.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then emit goto S"),
				["TX0215 5:28"],
				null,
				null),
			new(
				"E.TX0215.c",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then emit,, stop"),
				["TX0215 5:28"],
				null,
				null),
			new(
				"E.TX0216",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then emit, reset"),
				["TX0216 5:29"],
				null,
				null),
			new(
				"E.TX0217",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then emit, abort"),
				["TX0217 5:3"],
				null,
				null),
			new(
				"E.TX0218",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}`"),
				["TX0218 5:3"],
				Limited(TemplateLimits.Default with { MaxRules = 1 }),
				null),
			new(
				"E.TX0219",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}`"),
				["TX0219 5:3"],
				Limited(TemplateLimits.Default with { MaxRulesPerState = 1 }),
				null),
			new(
				"E.TX0220",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto Nowhere"),
				["TX0220 4:28"],
				null,
				null),
			new(
				"E.TX0220.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}(` then goto Nowhere"),
				["TX0301 5:9", "TX0220 5:29"],
				null,
				null),
			new(
				"E.TX0301.a",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}(`"),
				["TX0301 5:9"],
				null,
				null),
			new(
				"E.TX0301.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `a)|(b`"),
				["TX0301 5:9"],
				null,
				null),
			new(
				"E.TX0301.c",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `(?#{{OK}}`"),
				["TX0301 5:9"],
				null,
				null),
			new(
				"E.TX0302",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0112 2:7", "TX0302 4:9"],
				Limited(TemplateLimits.Default with { MaxPatternChars = 5 }),
				null),
			new(
				"E.TX0302.b",
				Lines("textextract 1", "field A `abcdef`", "state S", "  match `{{A}}`"),
				["TX0302 2:9"],
				Limited(TemplateLimits.Default with { MaxPatternChars = 5 }),
				null),
			new(
				"E.TX0303",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0303 4:9"],
				Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 3 }),
				null),
			new(
				"E.TX0304.a",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `(?<extra>y){{OK}}`"),
				["TX0304 5:9"],
				null,
				null),
			new(
				"E.TX0304.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `(?<OK>y){{OK}}`"),
				["TX0304 5:9"],
				null,
				null),
			new(
				"E.TX0305",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}} {{ 1 }}`"),
				["TX0305 5:9"],
				null,
				null),
			new(
				"E.TX0305.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{1A}}`"),
				["TX0305 5:9"],
				null,
				null),
			new(
				"E.SCAN-1",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `[{{]`"),
				[],
				null,
				null),
			new(
				"E.SCAN-2",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `[]{{OK}}]`", "  match `[^]{{OK}}]`"),
				[],
				null,
				null),
			new(
				"E.TX0306.a",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}} {{MISSING}}`"),
				["TX0306 5:9"],
				null,
				null),
			new(
				"E.TX0306.b",
				Lines("textextract 1", "field Vlan `\\d+`", "state S", "  match `{{VLAN}}`"),
				["TX0112 2:7", "TX0306 4:9"],
				null,
				null),
			new(
				"E.TX0306.c",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA}}`"),
				["TX0306 5:9"],
				null,
				null),
			new(
				"E.TX0307",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}} {{OK}}`"),
				["TX0307 5:9"],
				null,
				null),
			new(
				"E.TX0308",
				Lines("textextract 1", "field OK `y`", "field B `{{OK}}`", "state S", "  match `{{OK}}{{B}}`"),
				["TX0308 3:9"],
				null,
				null),
			new(
				"E.TX0309",
				Lines("textextract 1", "field OK `y`", "field B `(x`", "state S", "  match `{{OK}}{{B}}`"),
				["TX0309 3:9"],
				null,
				null),
			new(
				"E.TX0310",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}(?=\\s)`"),
				["TX0310 5:9"],
				null,
				null),
			new(
				"E.TX0310.b",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}(?#a(?=b)`"),
				["TX0310 5:9"],
				null,
				null),
			new(
				"E.BOM-1",
				Lines("\uFEFFtextextract 4", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				null),
			new(
				"E.RECOVERY-1",
				Lines("textextract 1", "# the field A keeps its place although its option is unknown", "field A `x` bogus", "field B = `y`", "field C `c`", "state S", "  match `{{A}}{{B}}`", "  match `{{C}}` then goto T", "  match `{{A}}` goto U", "state T", "  match `{{A}}`", "state U", "  match `{{A}}`"),
				["TX0105 3:13", "TX0004 4:9", "TX0306 7:9", "TX0212 9:17", "TX0206 12:7"],
				null,
				null),
			new(
				"E.RECOVERY-2",
				Lines("textextract 1", "field A `x`", "field ALT `y`", "state Bad-Name", "  match `{{A}}` then goto Next", "  match `{{ALT}}(`", "state Next", "  match `{{A}}` then goto Bad", "state Other", "  match `{{A}}` then goto Bad-Name"),
				["TX0202 4:7", "TX0301 6:9", "TX0220 8:27", "TX0206 9:7", "TX0220 10:27"],
				null,
				null),
			new(
				"E.RECOVERY-3",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}`", "  match `{{OK}}`", "  match `[`"),
				["TX0219 7:3"],
				Limited(TemplateLimits.Default with { MaxRulesPerState = 3 }),
				null),
			new(
				"E.RECOVERY-4",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then goto Missing", "  match `(`"),
				["TX0220 5:28", "TX0301 6:9"],
				null,
				null),
		];
	}

	private static TemplateOptions Limited(TemplateLimits limits)
	{
		return TemplateOptions.Default with { Limits = limits };
	}

	private static string Lines(params ReadOnlySpan<string> lines)
	{
		return ReadingTestSupport.Lines(lines);
	}
}
