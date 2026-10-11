// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the suggestion that a reading error appends when exactly one name or word is close to the one that was written: one
/// edit away, or two for a written name of six or more characters. An edit inserts, deletes or replaces one character, and
/// characters are compared exactly, case included.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DidYouMeanTests
{
	/// <summary>A text, the code of the error and its whole message.</summary>
	public static TheoryData<string, string, string> Messages
	{
		get
		{
			TheoryData<string, string, string> data = new();

			// Keywords of the version at the start of a line.
			data.Add(Lines("textextract 1", "feld A `x`", "state S", "  match `x`"), "TX0011", "Unknown keyword 'feld'. Did you mean 'field'?");
			data.Add(Lines("textextrac 1", "field A `x`"), "TX0011", "Unknown keyword 'textextrac'. Did you mean 'textextract'?");
			data.Add(Lines("textextract 2", "exampel \"e\""), "TX0011", "Unknown keyword 'exampel'. Did you mean 'example'?");
			data.Add(Lines("textextract 1", "exampel \"e\""), "TX0011", "Unknown keyword 'exampel'.");
			data.Add(Lines("textextract 2", "expec A \"1\""), "TX0011", "Unknown keyword 'expec'. Did you mean 'expect'?");
			data.Add(Lines("textextract 3", "fragmen w `x`"), "TX0011", "Unknown keyword 'fragmen'. Did you mean 'fragment'?");
			data.Add(Lines("textextract 2", "fragmen w `x`"), "TX0011", "Unknown keyword 'fragmen'.");

			// A swapped pair is two edits, which a name of five characters may not have.
			data.Add(Lines("textextract 1", "feild A `x`"), "TX0011", "Unknown keyword 'feild'.");

			// Field options of the version.
			data.Add(Option(1, "bakfill"), "TX0105", "'bakfill' is not a field option; the options are carry, backfill, collect, required, key and placeholder. Did you mean 'backfill'?");
			data.Add(Option(1, "ac"), "TX0105", "'ac' is not a field option; the options are carry, backfill, collect, required, key and placeholder.");
			data.Add(Option(2, "ac"), "TX0105", "'ac' is not a field option; the options are carry, backfill, collect, required, key, placeholder and as. Did you mean 'as'?");
			data.Add(Option(2, "defaul"), "TX0105", "'defaul' is not a field option; the options are carry, backfill, collect, required, key, placeholder and as.");
			data.Add(Option(3, "defaul"), "TX0105", "'defaul' is not a field option; the options are carry, backfill, collect, required, key, placeholder, as and default. Did you mean 'default'?");

			// Type words of the version; two close words give no suggestion.
			data.Add(Option(2, "as uin"), "TX0401", "'uin' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes. Did you mean 'uint'?");
			data.Add(Option(2, "as ipv5"), "TX0401", "'ipv5' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes.");
			data.Add(Option(2, "as decima"), "TX0401", "'decima' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration and bytes.");
			data.Add(Option(3, "as decima"), "TX0401", "'decima' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration, bytes, decimal, cidr4 and cidr6. Did you mean 'decimal'?");
			data.Add(Option(3, "as cidr"), "TX0401", "'cidr' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration, bytes, decimal, cidr4 and cidr6.");

			// States, with the case compared and the bound taken from the written name.
			data.Add(Goto("Next", "Nex"), "TX0220", "State 'Nex' is not declared. Did you mean 'Next'?");
			data.Add(Goto("Next", "next"), "TX0220", "State 'next' is not declared. Did you mean 'Next'?");
			data.Add(Goto("Next", "NEXT"), "TX0220", "State 'NEXT' is not declared.");
			data.Add(Goto("Alpha", "Alxhx"), "TX0220", "State 'Alxhx' is not declared.");
			data.Add(Goto("Alphas", "Alxhxs"), "TX0220", "State 'Alxhxs' is not declared. Did you mean 'Alphas'?");
			data.Add(Goto("Alphabet", "Alxhxbxt"), "TX0220", "State 'Alxhxbxt' is not declared.");
			data.Add(Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto Row3", "state Row1", "state Row2"), "TX0220", "State 'Row3' is not declared.");
			data.Add(
				Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto Headerz", "state Header", "state Headers1"),
				"TX0220",
				"State 'Headerz' is not declared.");

			// Field references.
			data.Add(Lines("textextract 1", "field HOSTNAME `y`", "state S", "  match `{{HOSTNAM}}`"), "TX0306", "Field 'HOSTNAM' is not declared. Did you mean 'HOSTNAME'?");
			data.Add(Lines("textextract 1", "field OK `y`", "state S", "  match `{{ok}}`"), "TX0306", "Field 'ok' is not declared.");

			// Fragments: only those of earlier lines, in a field, a rule and a fragment.
			data.Add(Fragments("field A `{{@octe}}`"), "TX0708", "Fragment 'octe' is not declared on an earlier line. Did you mean 'octet'?");
			data.Add(Fragments("fragment w `{{@octe}}`"), "TX0708", "Fragment 'octe' is not declared on an earlier line. Did you mean 'octet'?");
			data.Add(Lines("textextract 3", "fragment octet `x`", "field OK `y`", "state S", "  match `{{@octe}}{{OK}}`"), "TX0708", "Fragment 'octe' is not declared on an earlier line. Did you mean 'octet'?");
			data.Add(Lines("textextract 3", "field A `{{@octe}}`", "fragment octet `x`"), "TX0708", "Fragment 'octe' is not declared on an earlier line.");
			data.Add(Lines("textextract 3", "fragment word `{{@word}}`"), "TX0708", "Fragment 'word' is not declared on an earlier line.");

			// An unknown action is not given a suggestion.
			data.Add(Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then emi"), "TX0213", "Unknown action 'emi'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.");
			return data;
		}
	}

	private static string Option(int version, string option) =>
		Lines("textextract " + Inv(version), "field A `x` " + option, "state S", "  match `{{A}}`");

	private static string Goto(string declared, string written) =>
		Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto " + written, "state " + declared);

	private static string Fragments(string line) => Lines("textextract 3", "fragment octet `x`", line, "field OK `y`", "state S", "  match `{{OK}}`");

	/// <summary>The message of the error, suggestion included or not.</summary>
	/// <param name="source">The template text.</param>
	/// <param name="code">The code of the error.</param>
	/// <param name="expected">The expected message.</param>
	[Theory]
	[MemberData(nameof(Messages))]
	public void Read_UnknownName_SuggestsTheOneCloseNameOrNothing(string source, string code, string expected)
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(expected, result.Diagnostics.First(diagnostic => diagnostic.Code == code).Message);
	}

	/// <summary>A suggested name longer than 64 characters is cut like any other name of a message.</summary>
	[Fact]
	public void Read_SuggestedNameAbove64Characters_IsCut()
	{
		// Arrange
		string declared = new('A', 80);
		string source = Lines("textextract 1", "field " + declared + " `y`", "state S", "  match `{{" + declared[1..] + "}}`");
		TemplateOptions options = new() { Limits = TemplateLimits.Default with { MaxNameChars = 100 } };

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		Assert.Equal(
			"Field '" + new string('A', 64) + "...' is not declared. Did you mean '" + new string('A', 64) + "...'?",
			result.Diagnostics.First(static diagnostic => diagnostic.Code == DiagnosticCodes.TX0306).Message);
	}

	/// <summary>The catalog reader suggests nothing: its unknown keyword message is unchanged.</summary>
	[Fact]
	public void Read_UnknownCatalogDirective_HasNoSuggestion()
	{
		// Arrange
		string source = "catalog 1\nentr platform \"x\" command \"y\" uses z\n";

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(source);

		// Assert
		Assert.Equal("Unknown keyword 'entr'.", result.Diagnostics.First(static diagnostic => diagnostic.Code == DiagnosticCodes.TX0011).Message);
	}

	/// <summary>A very long unknown word costs no more than its length: it is compared with no word and the message stays cut.</summary>
	[Fact]
	public void Read_VeryLongUnknownWord_HasNoSuggestion()
	{
		// Arrange
		string word = new('f', 100_000);
		string source = Lines("textextract 1", word + " x");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal("Unknown keyword '" + new string('f', 64) + "...'.", result.Diagnostics.First(static diagnostic => diagnostic.Code == DiagnosticCodes.TX0011).Message);
	}
}
