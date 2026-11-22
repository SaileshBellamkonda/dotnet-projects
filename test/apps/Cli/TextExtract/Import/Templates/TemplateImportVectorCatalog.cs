// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Templates.TemplateImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Templates;

/// <summary>
/// The importer vectors of Appendix E.6 that concern a legacy template, one entry per vector, in document order: the diagnostic
/// vectors E.TX3002 to E.TX3052 (every variant), E.IMPORT-1 to E.IMPORT-4, E.IMPORT-6, E.IMPORT-7, E.IMPORT-ORDER-1 and E.IMPORT-ORDER-2. The
/// index vectors (E.TX3101 to E.TX3106, E.TX3051.c, E.TX3051.g, E.IMPORT-5) belong to the index tests, and E.GOLDEN-TEMPLATE has
/// its own tests. Every vector runs with <c>IncludeNotice = false</c>.
/// </summary>
internal static class TemplateImportVectorCatalog
{
	private const string VALUE_A = @"Value A (\S+)";
	private const string RULE_A = "  ^a ${A}";
	private const string FIELD_A = @"field A `\S+`";

	/// <summary>Returns every vector of a legacy template, in document order.</summary>
	/// <returns>The vectors.</returns>
	internal static IReadOnlyList<TemplateImportVector> All()
	{
		string name64 = new('n', 64);
		string name65 = new('n', 65);
		string name20 = new('n', 20);

		return
		[
			Failing("E.TX3002", Lines(VALUE_A, "", "Start", RULE_A, "", "Value B (\\S+)"), "TX3002 6:1"),
			Failing("E.TX3002.b", Lines(VALUE_A, "", "Start", RULE_A, "Value"), "TX3002 5:1"),
			Failing("E.TX3003.a", Lines("Value A", "", "Start", "  ^a"), "TX3003 1:1"),
			Failing("E.TX3003.b", Lines(@"Value A(\S+)", "", "Start", "  ^a"), "TX3003 1:1"),
			Failing("E.TX3004", Lines(@"Value Bogus A (\S+)", "", "Start", RULE_A), "TX3004 1:1"),
			Failing("E.TX3004.b", Lines(@"Value Key,Key,Bogus A (\S+)", "", "Start", RULE_A), "TX3004 1:1"),
			Failing("E.TX3005", Lines(@"Value Key,Key A (\S+)", "", "Start", RULE_A), "TX3005 1:1"),
			Failing("E.TX3006.a", Lines(@"Value A (\S+", "", "Start", RULE_A), "TX3006 1:1"),
			Failing("E.TX3006.b", Lines(@"Value A (?:\S+)", "", "Start", RULE_A), "TX3006 1:1"),
			Failing("E.TX3007", Lines(VALUE_A, @"Value a (\d+)", "", "Start", RULE_A), "TX3007 2:1"),
			Failing("E.TX3008", Lines(@"Value 1A (\S+)", "", "Start", "  ^a ${1A}"), "TX3008 1:1"),
			Failing(
				"E.TX3008.b",
				Lines(@"Value " + name64 + @" (\S+)", @"Value " + name65 + @" (\S+)", "", "Start", "  ^a ${" + name64 + "}"),
				"TX3008 2:1"),
			Failing("E.TX3008.c", Lines(@"Value KEY (\S+)", @"Value key (\S+)", "", "Start", "  ^a ${KEY}"), "TX3008 2:1"),
			Failing("E.TX3010", Lines(VALUE_A, "", "Start", RULE_A, "Other", "  ^b"), "TX3010 5:1"),
			Failing("E.TX3011", Lines(VALUE_A, "", "Start", RULE_A, "", "Not A Name", "  ^b"), "TX3011 6:1"),
			Failing("E.TX3012", Lines(VALUE_A, "", "Start", RULE_A, "", "Start", "  ^b"), "TX3012 6:1"),
			Failing("E.TX3012.b", Lines(VALUE_A, "", "Start", RULE_A, "", "EOF", "", "EOF"), "TX3012 8:1"),
			Failing("E.TX3013", Lines(VALUE_A, "", "Start", RULE_A, "", "EOF", "  ^b"), "TX3013 7:1"),
			Failing("E.TX3013.b", Lines(VALUE_A, "", "Start", RULE_A, "", "EOF", "  b ${B} ->Record"), "TX3013 7:1"),
			Failing("E.TX3014", Lines(VALUE_A, "", "Begin", RULE_A), "TX3014 1:1"),
			Failing("E.TX3015", Lines(VALUE_A, "", "Other", "  ^b", "", "Start", RULE_A), "TX3015 6:1"),
			Failing("E.TX3016", Lines("Start", "  ^a"), "TX3016 1:1"),
			Failing("E.TX3016.b", Lines(@"Value Bogus A (\S+)", @"Value 1B (\S+)", "", "Start", "  ^a"), "TX3004 1:1", "TX3008 2:1"),
			Failing("E.TX3020", Lines(VALUE_A, "", "Start", RULE_A, "", "  ^b"), "TX3020 6:1"),
			Failing("E.TX3020.b", Lines(VALUE_A, "", "Start", RULE_A, "", "  ^b ${A} -> Recrod"), "TX3020 6:1"),
			Failing("E.TX3021", Lines(VALUE_A, "", "Start", "  a ${A}"), "TX3021 4:1"),
			Failing("E.TX3022", Lines(VALUE_A, "", "Start", "  ^a ${A} ->Record"), "TX3022 4:1"),
			Failing("E.TX3023", Lines(VALUE_A, "", "Start", "  ^a ${A} -> Next -> Record"), "TX3023 4:1"),
			Failing("E.TX3024", Lines(VALUE_A, "", "Start", "  ^a ${A} -> Recrod now"), "TX3024 4:1"),
			Failing("E.TX3025.a", Lines(VALUE_A, "", "Start", "  ^a $A"), "TX3025 4:1"),
			Failing("E.TX3025.b", Lines(VALUE_A, "", "Start", @"  ^a \${A}"), "TX3025 4:1"),
			Failing("E.TX3026.a", Lines(VALUE_A, "", "Start", "  ^a ${B}"), "TX3026 4:1"),
			Failing("E.TX3026.b", Lines(@"Value NAME (\S+)", "", "Start", "  ^a ${name}"), "TX3026 4:1"),
			Failing("E.TX3028", Lines(VALUE_A, "", "Start", "  ^a ${A} -> Continue Other", "", "Other", "  ^b"), "TX3028 4:1"),
			Failing("E.TX3029.a", Lines(VALUE_A, "", "Start", "  ^a ${A}(?P<x>b)"), "TX3029 4:1"),
			Failing("E.TX3029.b", Lines(@"Value A (\S+)(?P<n>x)", "", "Start", RULE_A), "TX3029 1:1"),
			Failing(
				"E.TX3029.c",
				Lines(
					VALUE_A,
					"Value B ([${A}])",
					"",
					"Start",
					"  ^[${A}]",
					"  ^x[^a-c${A}]",
					"  ^[]${A}]",
					@"  ^\[${A}]",
					"  ^[$${A}]",
					"  ^[a]${A}[b]",
					"  ^[${C}]"),
				"TX3029 5:1",
				"TX3029 6:1",
				"TX3029 7:1",
				"TX3026 11:1"),
			Passing(
				"E.TX3050",
				Lines(VALUE_A, "", "Start", "  ^a ${A}-> Record"),
				Converted(FIELD_A, "", "state Start", "  match `a {{A}}-> Record`"),
				"TX3050 4:1"),
			Passing(
				"E.TX3050.b",
				Lines(VALUE_A, "", "Start", "  ^a-> x ${A}-> Record"),
				Converted(FIELD_A, "", "state Start", "  match `a-> x {{A}}-> Record`"),
				"TX3050 4:1"),
			Passing(
				"E.TX3050.c",
				Lines(VALUE_A, "", "Start", "  ^a-> x ${A} -> Record"),
				Converted(FIELD_A, "", "state Start", "  match `a-> x {{A}}` then emit")),
			Passing(
				"E.TX3050.d",
				Lines(VALUE_A, "", "Start", "  ^a ${A}->Record", "  ^b ${A}->", "  ^c ${A}-> (x)"),
				Converted(FIELD_A, "", "state Start", "  match `a {{A}}->Record`", "  match `b {{A}}->`", "  match `c {{A}}-> (x)`")),
			Failing("E.TX3050.e", Lines(VALUE_A, "", "Start", "  ^a-> x ${B}"), "TX3026 4:1", "TX3050 4:1"),
			Passing(
				"E.TX3051",
				Lines(VALUE_A, "", "Start", "  ^a{,3}${A}"),
				Converted(FIELD_A, "", "state Start", "  match `a{0,3}{{A}}`"),
				"TX3051 4:1"),
			Passing(
				"E.TX3051.b",
				Lines(@"Value A (\d{,2})", "", "Start", RULE_A),
				Converted(@"field A `\d{0,2}`", "", "state Start", "  match `a {{A}}`"),
				"TX3051 1:1"),
			Failing(
				"E.TX3051.d",
				Lines(VALUE_A, @"Value B (\d{,2})(?P<y>x)", "", "Start", "  ^a{,3}${C}"),
				"TX3029 2:1",
				"TX3026 5:1"),
			Passing(
				"E.TX3051.e",
				Lines(VALUE_A, "", "Start", "  ^[a{,3}]${A}", "  ^[]{,3}]${A}", "  ^[^]{,3}]${A}", @"  ^\[{,3}${A}", "  ^b{,2}${A}"),
				Converted(
					FIELD_A,
					"",
					"state Start",
					"  match `[a{,3}]{{A}}`",
					"  match `[]{,3}]{{A}}`",
					"  match `[^]{,3}]{{A}}`",
					@"  match `\[{0,3}{{A}}`",
					"  match `b{0,2}{{A}}`"),
				"TX3051 7:1",
				"TX3051 8:1"),
			Passing(
				"E.TX3051.f",
				Lines(@"Value A ([a{,2}]x{,2})", @"Value B (\S+)(?=[b{,3}]|z{,4})", "", "Start", "  ^a ${A}${B}"),
				Converted(@"field A `[a{,2}]x{0,2}`", @"field B `\S+`", "", "state Start", @"  match `a {{A}}{{B}}(?=[b{,3}]|z{0,4})`"),
				"TX3051 1:1",
				"TX3051 2:1",
				"TX3052 2:1",
				"TX0310 7:9"),
			Passing(
				"E.TX3052",
				Lines(@"Value A (\S+)(?=\s)", "", "Start", RULE_A),
				Converted(FIELD_A, "", "state Start", @"  match `a {{A}}(?=\s)`"),
				"TX3052 1:1",
				"TX0310 6:9"),
			Failing("E.TX3003.c", Lines("Value", "", "Start", "  ^a"), "TX3003 1:1"),
			Failing("E.TX3010.b", Lines(VALUE_A, "", "Start", RULE_A, "# a note", "Other", "  ^b"), "TX3010 6:1"),
			Failing("E.TX3010.c", Lines(VALUE_A, "", "Start", "Other", RULE_A), "TX3010 4:1"),
			Failing("E.TX3010.d", Lines(VALUE_A, "", "Start", RULE_A, "Not A Name", "  ^b"), "TX3010 5:1"),
			Passing(
				"E.TX3010.e",
				Lines(VALUE_A, "Start", RULE_A),
				Lines("textextract 1", "", FIELD_A, "state Start", "  match `a {{A}}`")),
			Failing("E.TX3011.b", Lines(VALUE_A, "", "Start", RULE_A, "", "Not A Name", "  ^b", "  ^c", "", "  ^d"), "TX3011 6:1", "TX3020 10:1"),
			Failing(
				"E.TX3011.c",
				Lines(VALUE_A, "", "Start", RULE_A, "", name64, "  ^b", "", name65, "  ^c"),
				"TX3011 9:1"),
			Passing(
				"E.IMPORT-1",
				Lines("Value Required A (\\S+)", "Value List B (\\S+)", "", "Start", "  ^a ${A} -> Next End", "  ^b ${B} -> Error \"\""),
				Converted(
					@"field A `\S+` required",
					@"field B `\S+` collect placeholder ""None""",
					"",
					"state Start",
					"  match `a {{A}}` then stop",
					"  match `b {{B}}` then abort")),
			Passing(
				"E.IMPORT-2",
				Lines(VALUE_A, "", "Start", "  ^a ${A} ->", "  ^b ${A} -> "),
				Converted(FIELD_A, "", "state Start", "  match `a {{A}}`", "  match `b {{A}}`")),
			Failing("E.IMPORT-3", Lines(VALUE_A, "", "Start", RULE_A), TemplateLimits.Default with { MaxTemplateChars = 20 }, "TX0001 1:1"),
			Failing("E.IMPORT-4", Lines("Start", RULE_A), TemplateLimits.Default with { MaxTemplateChars = 10 }, "TX0001 1:1"),
			Failing(
				"E.IMPORT-6",
				Lines(@"Value " + name20 + @" (\S+)", "", "Start", "  ^a ${" + name20 + "}"),
				TemplateLimits.Default with { MaxNameChars = 10 },
				"TX0109 1:1",
				"TX0103 3:7",
				"TX0306 6:9"),
			Failing("E.IMPORT-7", Lines(VALUE_A, "", "Start", RULE_A), TemplateLimits.Default with { MaxTemplateChars = 59 }, "TX0001 1:1"),
			Failing(
				"E.IMPORT-ORDER-1",
				Lines(
					VALUE_A,
					"",
					"Start",
					"  ^a $A -> Recrod now",
					"  b ${A} ->Record",
					"  ^c ${A} -> Next -> Record",
					"  ^d $A ->Record",
					"  ^e ${B} (?P<x>z)",
					"  ^f (?P<x>z) ${B}",
					"  ^g(?P<x>z)",
					"  ^h ${A} -> Continue Other"),
				"TX3024 4:1",
				"TX3021 5:1",
				"TX3023 6:1",
				"TX3022 7:1",
				"TX3026 8:1",
				"TX3026 9:1",
				"TX3029 10:1",
				"TX3028 11:1"),
			Failing(
				"E.IMPORT-ORDER-2",
				Lines(
					@"Value Bogus A (\S+",
					@"Value 1B (\S+",
					@"Value Key,Key,Bogus C (\S+)",
					@"Value 1D (?P<x>\S+)",
					@"Value E (\S+)",
					@"Value e (\S+)(?P<y>x)",
					@"Value F (\S+)(?P<y>x)",
					"",
					"Start",
					"  ^a ${E}"),
				"TX3004 1:1",
				"TX3006 2:1",
				"TX3004 3:1",
				"TX3006 4:1",
				"TX3007 6:1",
				"TX3029 7:1"),
		];
	}

	private static TemplateImportVector Failing(string id, string legacy, params ReadOnlySpan<string> diagnostics)
	{
		return new TemplateImportVector(id, legacy, diagnostics.ToArray(), null, null);
	}

	private static TemplateImportVector Failing(string id, string legacy, TemplateLimits limits, params ReadOnlySpan<string> diagnostics)
	{
		return new TemplateImportVector(id, legacy, diagnostics.ToArray(), null, limits);
	}

	private static TemplateImportVector Passing(string id, string legacy, string converted, params ReadOnlySpan<string> diagnostics)
	{
		return new TemplateImportVector(id, legacy, diagnostics.ToArray(), converted, null);
	}
}
