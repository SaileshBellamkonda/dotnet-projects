// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The second part of the reading vectors: the vectors of format version 2 and the pins of format version 1 (see the first part for the vectors of
/// version 1).
/// </summary>
internal static partial class ReadingVectorCatalog
{
	/// <summary>
	/// Returns the reading vectors of format version 2 (Appendix E.1: the header versions, the type annotation and the example block), in
	/// document order. They need an engine that reads version 2 and are run by <c>ReadingVectorFormatVersion2Tests</c>; a few of them
	/// hold for version 1 as well and are listed here because their subject is version 2.
	/// </summary>
	/// <returns>The vectors.</returns>
	internal static IReadOnlyList<ReadingVector> FormatVersion2()
	{
		return
		[
			new(
				"E.VERSION-1",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"),
				[],
				null,
				null),
			new(
				"E.VERSION-2",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`"),
				[],
				null,
				null),
			new(
				"E.VERSION-3",
				Lines("textextract 4", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '4' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-4",
				Lines("textextract 0", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '0' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-5",
				Lines("textextract 02", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '02' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-6",
				Lines("textextract `2`", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '`2`' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-7",
				Lines("textextract `1`", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '`1`' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-8",
				Lines("textextract", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:12"],
				null,
				["Format version '' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-9.a",
				Lines("textextract 10", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '10' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-9.b",
				Lines("textextract 1a", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '1a' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-9.c",
				Lines("textextract one", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version 'one' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-9.d",
				Lines("textextract -1", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '-1' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-9.e",
				Lines("textextract \"2\"", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '\"2\"' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-10",
				Lines("textextract 2.0", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0004 1:14", "TX0002 2:1"],
				null,
				null),
			new(
				"E.VERSION-11",
				Lines("\uFEFFtextextract 4", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13"],
				null,
				["Format version '4' is not supported; this engine reads versions 1 to 3."]),
			new(
				"E.VERSION-12",
				Lines("\uFEFFtextextract 2", "field OK `y`", "state S", "  match `{{OK}}`"),
				[],
				null,
				null),
			new(
				"E.VERSION-13",
				Lines("textextract 4", "include common", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13", "TX0011 2:1"],
				null,
				null),
			new(
				"E.VERSION-14",
				Lines("textextract 4", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0003 1:13", "TX0105 3:15", "TX0105 3:18"],
				null,
				["Format version '4' is not supported; this engine reads versions 1 to 3.", "'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.", "'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder."]),
			new(
				"E.VERSION-15",
				Lines("example \"e\"", "textextract 2", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0002 1:1", "TX0011 1:1"],
				null,
				null),
			new(
				"E.VERSION-16.a",
				Lines("textextract 2", "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0009 2:1"],
				null,
				["The header 'textextract 2' appears more than once."]),
			new(
				"E.VERSION-16.b",
				Lines("textextract 1", "textextract 2", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0009 2:1"],
				null,
				["The header 'textextract 1' appears more than once."]),
			new(
				"E.VERSION-16.c",
				Lines("textextract 4", "textextract 2", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0003 1:13", "TX0009 2:1"],
				null,
				["Format version '4' is not supported; this engine reads versions 1 to 3.", "The header 'textextract 4' appears more than once."]),
			new(
				"E.VERSION-16.d",
				Lines("textextract 2 extra", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0012 1:15"],
				null,
				["Unexpected 'extra'; the line should end here."]),
			new(
				"E.VERSION-16.e",
				Lines("textextract 2", "textextract 1", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0009 2:1"],
				null,
				["The header 'textextract 2' appears more than once."]),
			new(
				"E.VERSION-16.f",
				Lines("textextract 1", "textextract 2", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0009 2:1", "TX0105 4:15", "TX0105 4:18"],
				null,
				["The header 'textextract 1' appears more than once.", "'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.", "'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder."]),
			new(
				"E.VERSION-17",
				Lines("field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0002 1:1"],
				null,
				["The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'."]),
			new(
				"E.TX0010.v2",
				Lines("textextract 2", "field OK `y`", "`x`", "state S", "  match `{{OK}}`"),
				["TX0010 3:1"],
				null,
				["A line must start with a keyword: textextract, field, at-end, state, match."]),
			new(
				"E.PIN-5.b",
				Lines("textextract 2", "type OK int", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0011 2:1"],
				null,
				["Unknown keyword 'type'."]),
			new(
				"E.PIN-5.c",
				Lines("textextract 2", "as OK int", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0011 2:1"],
				null,
				["Unknown keyword 'as'."]),
			new(
				"E.PIN-6.b",
				Lines("textextract 2", "field example `x`", "field input `y`", "field expect `z`", "state example", "  match `{{example}}{{input}}{{expect}}`"),
				[],
				null,
				null),
			new(
				"E.PIN-7.a",
				Lines("textextract 2", "field OK `y`", "field as `x`", "state S", "  match `{{OK}}`"),
				["TX0111 3:7"],
				null,
				["'as' is a reserved word and cannot be used as a name."]),
			new(
				"E.PIN-7.b",
				Lines("textextract 2", "field OK `y`", "field type `x`", "state S", "  match `{{OK}}`"),
				["TX0111 3:7"],
				null,
				["'type' is a reserved word and cannot be used as a name."]),
			new(
				"E.TX0401.a",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as integer", "state S", "  match `{{OK}}{{N}}`"),
				["TX0401 3:18"],
				null,
				["'integer' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes."]),
			new(
				"E.TX0401.b",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as carry", "state S", "  match `{{OK}}{{N}}`"),
				["TX0401 3:18"],
				null,
				["'carry' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes."]),
			new(
				"E.TX0401.c",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as INT", "state S", "  match `{{OK}}{{N}}`"),
				["TX0401 3:18"],
				null,
				null),
			new(
				"E.TX0401.d",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as foo as int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0401 3:18"],
				null,
				null),
			new(
				"E.TX0402.a",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as", "state S", "  match `{{OK}}{{N}}`"),
				["TX0402 3:15"],
				null,
				["'as' must be followed by a type name."]),
			new(
				"E.TX0402.b",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as `x`", "state S", "  match `{{OK}}{{N}}`"),
				["TX0402 3:15", "TX0012 3:18"],
				null,
				null),
			new(
				"E.TX0402.c",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as \"int\"", "state S", "  match `{{OK}}{{N}}`"),
				["TX0402 3:15", "TX0012 3:18"],
				null,
				null),
			new(
				"E.TX0106.as",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as int as uint", "state S", "  match `{{OK}}{{N}}`"),
				["TX0106 3:22"],
				null,
				["Option 'as' is given twice."]),
			new(
				"E.TX0108.d",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` collect as int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0108 3:23"],
				null,
				["'as' cannot be combined with 'collect'."]),
			new(
				"E.TX0108.e",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` collect as integer", "state S", "  match `{{OK}}{{N}}`"),
				["TX0401 3:26"],
				null,
				null),
			new(
				"E.TX0105.v2",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` type int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0105 3:15", "TX0105 3:20"],
				null,
				["'type' is not a field option; the options are carry, backfill, collect, required, key, placeholder and as.", "'int' is not a field option; the options are carry, backfill, collect, required, key, placeholder and as."]),
			new(
				"E.TYPE-1",
				Lines("textextract 2", "field A `x` as int", "field B `x` as uint", "field C `x` as bool", "field D `x` as ipv4", "field E `x` as ipv6", "field F `x` as mac", "field G `x` as duration", "field H `x` as bytes", "field I `x` as int key required", "field J `x` as uint carry", "field K `x` as ipv6 backfill", "state S", "  match `{{A}}{{B}}{{C}}{{D}}{{E}}{{F}}{{G}}{{H}}{{I}}{{J}}{{K}}`"),
				[],
				null,
				null),
			new(
				"E.TYPE-2",
				Lines("textextract 2", "field OK `y`", "field N `[a-z]+` as int", "state S", "  match `{{OK}}{{N}}`"),
				[],
				null,
				null),
			new(
				"E.TYPE-3",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}`"),
				["TX0112 3:7"],
				null,
				["Field 'N' is never referenced by a rule; its value is always empty."]),
			new(
				"E.EXAMPLE-1",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\""),
				[],
				null,
				null),
			new(
				"E.TX0501.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example", "  input `y`", "  expect OK \"y\""),
				["TX0501 5:1"],
				null,
				["Expected: example \"NAME\"."]),
			new(
				"E.TX0501.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example `e`", "  input `y`", "  expect OK \"y\""),
				["TX0501 5:1"],
				null,
				null),
			new(
				"E.TX0012.example",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\" x", "  input `y`", "  expect OK \"y\""),
				["TX0012 5:13"],
				null,
				["Unexpected 'x'; the line should end here."]),
			new(
				"E.TX0012.input",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y` x", "  expect OK \"y\""),
				["TX0012 6:13"],
				null,
				["Unexpected 'x'; the line should end here."]),
			new(
				"E.TX0503.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "  input `y`"),
				["TX0503 5:3"],
				null,
				["An input or expect line must follow an example line."]),
			new(
				"E.TX0503.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "  expect OK \"y\""),
				["TX0503 5:3"],
				null,
				null),
			new(
				"E.TX0504.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input y", "  expect OK \"y\""),
				["TX0504 6:3"],
				null,
				["Expected: input `TEXT`."]),
			new(
				"E.TX0504.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input", "  expect OK \"y\""),
				["TX0504 6:3"],
				null,
				null),
			new(
				"E.TX0505.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect"),
				["TX0505 7:3"],
				null,
				["Expected: expect NAME VALUE[, NAME VALUE ...]; a VALUE is an integer, true, false or a \"string\"."]),
			new(
				"E.TX0505.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK"),
				["TX0505 7:3"],
				null,
				null),
			new(
				"E.TX0505.c",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect \"OK\" \"y\""),
				["TX0505 7:3"],
				null,
				null),
			new(
				"E.TX0505.d",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK up"),
				["TX0505 7:3"],
				null,
				null),
			new(
				"E.TX0505.e",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK True"),
				["TX0505 7:3"],
				null,
				null),
			new(
				"E.TX0506.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\","),
				["TX0506 7:16"],
				null,
				["Cells are separated by single commas, and the line must not start or end with a comma."]),
			new(
				"E.TX0506.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\" OK \"z\""),
				["TX0506 7:17"],
				null,
				null),
			new(
				"E.TX0506.c",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\",, OK \"z\""),
				["TX0506 7:17"],
				null,
				null),
			new(
				"E.TX0506.d",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect , OK \"y\""),
				["TX0506 7:10"],
				null,
				null),
			new(
				"E.TX0506.e",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\" \"z\""),
				["TX0506 7:17"],
				null,
				null),
			new(
				"E.TX0507.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect NOPE \"y\""),
				["TX0507 7:10"],
				null,
				["Field 'NOPE' is not declared."]),
			new(
				"E.TX0507.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect ok \"y\""),
				["TX0507 7:10"],
				null,
				["Field 'ok' is not declared."]),
			new(
				"E.TX0508",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\", OK \"z\""),
				["TX0508 7:18"],
				null,
				["Field 'OK' is given twice in one expect line; only a list field takes several items."]),
			new(
				"E.TX0509.a",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`", "example \"e\"", "  input `y5`", "  expect OK \"y\", N \"abc\""),
				["TX0509 8:20"],
				null,
				["The text for field 'N' is not a valid int."]),
			new(
				"E.TX0509.b",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`", "example \"e\"", "  input `y5`", "  expect OK \"y\", N 5", "  expect OK \"y\", N 007", "  expect OK \"y\", N -5", "  expect OK \"y\", N \"+5\"", "  expect OK \"y\", N \"\""),
				[],
				null,
				null),
			new(
				"E.TX0509.c",
				Lines("textextract 2", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`", "example \"e\"", "  input `y5`", "  expect OK \"y\", N true"),
				["TX0509 8:20"],
				null,
				null),
			new(
				"E.TX0510.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\"", "field B `z`"),
				["TX0510 8:1"],
				null,
				["A field line cannot follow an example."]),
			new(
				"E.TX0510.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\"", "state T"),
				["TX0510 8:1"],
				null,
				["A state line cannot follow an example."]),
			new(
				"E.TX0510.c",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\"", "  match `y`"),
				["TX0510 8:3"],
				null,
				["A match line cannot follow an example."]),
			new(
				"E.EXAMPLE-2",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\"", "at-end discard"),
				[],
				null,
				null),
			new(
				"E.EXAMPLE-2.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "at-end discard", "  expect OK \"y\""),
				[],
				null,
				null),
			new(
				"E.EXAMPLE-3",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\"", "example \"e\"", "example \"\"", "  input ``"),
				[],
				null,
				null),
			new(
				"E.EXAMPLE-4",
				Lines("textextract 2", "field OK `y`", "field U `z`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\", U \"z\""),
				["TX0112 3:7"],
				null,
				["Field 'U' is never referenced by a rule; its value is always empty."]),
			new(
				"E.EXAMPLE-5",
				Lines("textextract 2", "field OK `y`", "field L `\\S+` collect", "state S", "  match `{{OK}}{{L}}`", "example \"e\"", "  input `ya`", "  expect OK \"y\", L \"a\", L \"b\""),
				[],
				null,
				null),
			new(
				"E.EXAMPLE-6",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `{{NOPE}} ( ``x`", "  expect OK \"y\""),
				[],
				null,
				null),
			new(
				"E.EXAMPLE-7.a",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\""),
				["TX0001 1:1"],
				Limited(TemplateLimits.Default with { MaxTemplateChars = 91 }),
				null),
			new(
				"E.EXAMPLE-7.b",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\""),
				[],
				Limited(TemplateLimits.Default with { MaxTemplateChars = 92 }),
				null),
			new(
				"E.EXAMPLE-7.c",
				Lines("textextract 2", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\""),
				[],
				Limited(TemplateLimits.Default with { MaxRules = 1, MaxRulesPerState = 1 }),
				null),
		];
	}

	/// <summary>
	/// Returns the vectors that pin how a file of format version 1 is read (Appendix E.1: <c>as</c>, <c>type</c>, <c>example</c>, <c>input</c> and
	/// <c>expect</c> under the header <c>textextract 1</c>). They hold for the engine that reads version 1 only and must hold unchanged for the
	/// engine that reads version 2; they are run by <c>VersionOnePinTests</c>.
	/// </summary>
	/// <returns>The vectors.</returns>
	internal static IReadOnlyList<ReadingVector> VersionOnePins()
	{
		return
		[
			new(
				"E.PIN-1",
				Lines("textextract 1", "field OK `y`", "field N `\\d+` as int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0105 3:15", "TX0105 3:18"],
				null,
				["'as' is not a field option; the options are carry, backfill, collect, required, key and placeholder.", "'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder."]),
			new(
				"E.PIN-2",
				Lines("textextract 1", "field OK `y`", "field N `\\d+` type int", "state S", "  match `{{OK}}{{N}}`"),
				["TX0105 3:15", "TX0105 3:20"],
				null,
				["'type' is not a field option; the options are carry, backfill, collect, required, key and placeholder.", "'int' is not a field option; the options are carry, backfill, collect, required, key and placeholder."]),
			new(
				"E.PIN-3",
				Lines("textextract 1", "example \"e\"", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0011 2:1"],
				null,
				["Unknown keyword 'example'."]),
			new(
				"E.PIN-4.a",
				Lines("textextract 1", "input `y`", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0011 2:1"],
				null,
				["Unknown keyword 'input'."]),
			new(
				"E.PIN-4.b",
				Lines("textextract 1", "expect OK \"y\"", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0011 2:1"],
				null,
				["Unknown keyword 'expect'."]),
			new(
				"E.PIN-5.a",
				Lines("textextract 1", "type OK int", "field OK `y`", "state S", "  match `{{OK}}`"),
				["TX0011 2:1"],
				null,
				["Unknown keyword 'type'."]),
			new(
				"E.PIN-6.a",
				Lines("textextract 1", "field example `x`", "field input `y`", "field expect `z`", "state example", "  match `{{example}}{{input}}{{expect}}`"),
				[],
				null,
				null),
			new(
				"E.EXAMPLE-8",
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "example \"e\"", "  input `y`", "  expect OK \"y\""),
				["TX0011 5:1", "TX0011 6:3", "TX0011 7:3"],
				null,
				["Unknown keyword 'example'.", "Unknown keyword 'input'.", "Unknown keyword 'expect'."]),
		];
	}
}
