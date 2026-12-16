// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class FragmentTests
{
	/// <summary>The same messages of versions 1 and 2 are unchanged.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void Parse_ExpandedLengthInAnOlderVersion_KeepsTheMessage(int version)
	{
		// Arrange
		TemplateOptions tight = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 4 });

		// Act & Assert
		Assert.Equal(
			"The pattern has 8 characters after field patterns are inserted; the limit is 4.",
			Message(Lines("textextract " + Inv(version), "field OK `y`", "state S", "  match `{{OK}}`"), "TX0303", tight));
	}

	/// <summary>The length of a rule counts the fragments it references, and a rule of exactly the limit is accepted.</summary>
	[Fact]
	public void Parse_RuleLength_CountsTheFragments()
	{
		// Arrange: (?:xxxx) is 8 characters and (?<F>y) is 7.
		string source = Lines(HEADER, "fragment a `xxxx`", "field F `y`", "state S", "  match `{{@a}}{{F}}`");

		// Act & Assert
		_ = ParseClean(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 15 }));
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 14 }), Error("TX0303 5:9"));
	}

	/// <summary>The length of a field pattern that references a fragment counts the expansion, and rules of a rejected field are silent.</summary>
	[Fact]
	public void Parse_FieldPatternLength_CountsTheFragments()
	{
		// Arrange: the field expands to (?:xxxx)z, 9 characters; the rule to (?<F>(?:xxxx)z), 15.
		string source = Lines(HEADER, "fragment a `xxxx`", "field F `{{@a}}z`", "state S", "  match `{{F}}`");

		// Act & Assert
		_ = ParseClean(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 15 }));
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 9 }), Error("TX0303 5:9"));
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 }), Error("TX0303 3:9"));
	}

	/// <summary>A fragment declaration is checked against the expanded-length limit, and a rejected fragment silences what references it.</summary>
	[Fact]
	public void Parse_FragmentOverTheLimit_IsReportedOnceAndSilencesItsUsers()
	{
		// Arrange
		string source = Lines(HEADER, "fragment a `xxxxx`", "fragment b `{{@a}}`", "field F `{{@b}}`", "field OK `y`", "state S", "  match `{{@a}}{{OK}}`", "  match `{{F}}`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 4 }), Error("TX0303 2:12"));
	}

	/// <summary>
	/// A rejected fragment is not reported again by the fragments and patterns that reference it: the fragment in the middle would not
	/// compile on its own either, so a pattern that was built from it would be reported.
	/// </summary>
	[Fact]
	public void Parse_ReferenceToARejectedFragment_IsSilentDownTheChain()
	{
		// Arrange
		string source = Lines(HEADER, "fragment bad `(`", "fragment mid `({{@bad}}`", "field A `{{@mid}}`", "field OK `y`", "state S", "  match `{{A}}{{OK}}`", "  match `{{@mid}}{{OK}}`");

		// Act & Assert
		AssertFindings(source, null, Error("TX0706 2:14"));
	}

	/// <summary>A field pattern without a fragment reference keeps the checks it had, even when the expanded limit is below its length.</summary>
	/// <param name="version">The format version.</param>
	[Theory]
	[InlineData(2)]
	[InlineData(3)]
	public void Parse_FieldWithoutAReferenceLongerThanTheExpandedLimit_IsAccepted(int version)
	{
		// Arrange
		string source = Lines("textextract " + Inv(version), "field LONG `abcdefghijklmnop`", "field F `y`", "state S", "  match `{{F}}`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 }), Warning("TX0112 2:7"));
	}

	/// <summary>The literal of a fragment is limited like any other pattern literal.</summary>
	[Fact]
	public void Parse_FragmentLiteralOverThePatternLimit_IsTooLong()
	{
		// Arrange
		string source = Lines(HEADER, "fragment w `abcdefghi`", "field F `{{@w}}`", "state S", "  match `{{F}}`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxPatternChars = 8 }), Error("TX0302 2:12"));
	}

	/// <summary>A fragment name is limited like a field name.</summary>
	[Fact]
	public void Parse_FragmentNameOverTheNameLimit_IsInvalid()
	{
		// Arrange
		string source = Inserted("fragment abcde `x`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxNameChars = 4 }), Error("TX0703 2:10"));
	}

	/// <summary>The limit of the pattern text counts a fragment pattern: the vector of the specification with ten doubling fragments.</summary>
	[Fact]
	public void Parse_DoublingChain_IsRejectedAtTheTenthFragmentAlone()
	{
		// Arrange
		string source = DoublingChain(10);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(["TX0303 12:14 Error"], Findings(result));
		Assert.Equal(
			"The pattern has 18424 characters after fragments and field patterns are inserted; the limit is 16384.",
			Assert.Single(result.Diagnostics).Message);
	}

	/// <summary>The ninth fragment of the chain is below the limit, so a field and a rule that use it are valid.</summary>
	[Fact]
	public void Parse_DoublingChainBelowTheLimit_IsValid()
	{
		// Arrange
		string source = DoublingChain(9);

		// Act
		TextExtractTemplate template = ParseValid(source);

		// Assert
		Assert.Equal(9208 + 4, template.Fields[0].Pattern.Length);
	}

	/// <summary>
	/// The expanded length is computed before anything is built: a fragment, a field and a rule that each refer 2000 times to a fragment
	/// of 9208 characters (18 million characters each) are refused without building one of them, and a chain of sixty doubling fragments,
	/// whose expansion would not fit in memory, is reported as one error.
	/// </summary>
	[Fact]
	public void Parse_OversizedExpansion_IsRefusedBeforeAnythingIsBuilt()
	{
		// Arrange
		string references = string.Concat(Enumerable.Repeat("{{@f9}}", 2000));
		List<string> lines = [.. DoublingFragments(9)];
		lines.Add("fragment big `" + references + "`");
		lines.Add("field A `" + references + "`");
		lines.Add("field OK `y`");
		lines.Add("state S");
		lines.Add("  match `" + references + "{{OK}}`");
		lines.Add("  match `{{A}}`");
		string source = Lines([.. lines]);
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 20_000 });
		_ = TextExtractTemplate.Parse(DoublingChain(10));
		long before = GC.GetAllocatedBytesForCurrentThread();

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		TemplateParseResult sixty = TextExtractTemplate.Parse(DoublingChain(60));

		// Assert: building one of the three would take more than 36 million bytes.
		Assert.Equal(
			["TX0710 12:10 Warning", "TX0303 12:14 Error", "TX0303 13:9 Error", "TX0303 16:9 Error"],
			Findings(result));
		Assert.True(allocated < 8_000_000, "Reading allocated " + allocated.ToString(CultureInfo.InvariantCulture) + " bytes.");
		Assert.Equal(["TX0303 12:14 Error"], Findings(sixty));
	}

	/// <summary>A deep chain of fragments expands to the pattern of its levels.</summary>
	[Fact]
	public void Parse_ChainOfThreeThousandFragments_Expands()
	{
		// Arrange
		const int DEPTH = 3000;
		List<string> lines = [HEADER, "fragment f0 `x`"];
		for (int i = 1; i < DEPTH; i++)
		{
			lines.Add("fragment f" + Inv(i) + " `{{@f" + Inv(i - 1) + "}}`");
		}

		lines.Add("field A `{{@f" + Inv(DEPTH - 1) + "}}`");
		lines.Add("state S");
		lines.Add("  match `{{A}}$` then emit");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 1_000_000 });

		// Act
		TextExtractTemplate template = ParseValid(Lines([.. lines]), options);

		// Assert: each reference wraps the level below in (?:), four characters.
		Assert.Equal(1 + (4 * DEPTH), template.Fields[0].Pattern.Length);
		Assert.StartsWith("(?:(?:(?:", template.Fields[0].Pattern, StringComparison.Ordinal);
		ExtractResult result = template.Extract("x\n");
		Assert.Equal("x", Assert.Single(result.Records)[0].Text);
	}

	/// <summary>The lint of a template with fragments sees the expanded pattern of the rule.</summary>
	[Fact]
	public void Parse_ConstructInAFragment_MakesTheRuleBacktrack()
	{
		// Arrange
		string source = Lines(HEADER, "fragment ahead `(?=x)`", "field A `x`", "state S", "  match `{{@ahead}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseValid(source);

		// Assert
		Assert.Equal(1, template.BacktrackingRuleCount);
	}

	/// <summary>The first problem of a fragment literal, left to right, ends its examination.</summary>
	/// <param name="line">The inserted line.</param>
	/// <param name="code">The code reported at the literal.</param>
	[Theory]
	[InlineData("fragment w `{{@nope}}{{OK}}`", "TX0708")]
	[InlineData("fragment w `{{OK}}{{@nope}}`", "TX0707")]
	[InlineData("fragment w `{{ x}}{{OK}}`", "TX0305")]
	[InlineData("fragment w `{{OK}}{{ x}}`", "TX0707")]
	public void Parse_SeveralProblemsInOneFragment_ReportTheFirstFromTheLeft(string line, string code) =>
		AssertFindings(Inserted(line), null, Warning("TX0710 2:10"), Error(code + " 2:12"));

	/// <summary>A well-formed reference uses its fragment even when an earlier problem of the same literal is the one reported.</summary>
	/// <param name="line">The line that references the fragment <c>w</c>.</param>
	/// <param name="expected">The diagnostics, joined by <c>|</c>.</param>
	[Theory]
	[InlineData("field A `{{ x}}{{@w}}`", "TX0112 3:7 Warning|TX0305 3:9 Error")]
	[InlineData("field A `{{OK}}{{@w}}`", "TX0112 3:7 Warning|TX0308 3:9 Error")]
	[InlineData("fragment v `{{OK}}{{@w}}`", "TX0710 3:10 Warning|TX0707 3:12 Error")]
	public void Parse_ReferenceBehindAnotherProblem_StillUsesTheFragment(string line, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(expected);

		// Act & Assert
		AssertFindings(Inserted("fragment w `x`", line), null, expected.Split('|'));
	}

	/// <summary>A fragment whose literal is empty is rejected, so a pattern that references it reports nothing of its own.</summary>
	[Fact]
	public void Parse_EmptyFragment_SilencesWhatReferencesIt()
	{
		// Arrange: the field and the second rule would not compile if the fragment were expanded.
		string source = Lines(HEADER, "fragment w ``", "field A `{{@w}}(`", "field OK `y`", "state S", "  match `{{A}}{{OK}}`", "  match `{{@w}}(`");

		// Act & Assert
		AssertFindings(source, null, Error("TX0705 2:12"));
	}

	/// <summary>
	/// A fragment whose literal is over the pattern limit is not scanned: the reference inside it is not reported, and a pattern that
	/// references the fragment reports nothing of its own.
	/// </summary>
	[Fact]
	public void Parse_OverlongFragment_IsNotScannedAndSilencesWhatReferencesIt()
	{
		// Arrange: every other literal is within the limit of eight characters.
		string source = Lines(HEADER, "fragment w `{{@nope}}`", "field A `{{@w}}(`", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{A}}(`", "  match `{{@w}}(`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxPatternChars = 8 }), Error("TX0302 2:12"));
	}

	/// <summary>A field that a rejected fragment rejects silences the rules that use the field, as any rejected field does.</summary>
	[Fact]
	public void Parse_FieldRejectedByAFragment_SilencesItsRules()
	{
		// Arrange: neither rule would compile.
		string source = Lines(HEADER, "fragment bad `(`", "field A `{{@bad}}`", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{A}}(`", "  match `{{@bad}}(`");

		// Act & Assert
		AssertFindings(source, null, Error("TX0706 2:14"));
	}

	/// <summary>The references of a rule are resolved before a rejected fragment ends its examination.</summary>
	[Fact]
	public void Parse_RuleWithARejectedFragment_StillReportsItsReferenceProblem()
	{
		// Arrange
		string source = Lines(HEADER, "fragment bad `(`", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{@bad}}{{NOPE}}`");

		// Act & Assert
		AssertFindings(source, null, Error("TX0706 2:14"), Error("TX0306 6:9"));
	}

	/// <summary>A rejected fragment ends the examination of a literal before its expanded length is checked.</summary>
	[Fact]
	public void Parse_ReferenceToARejectedFragment_IsNotCheckedForItsLength()
	{
		// Arrange: without the rejected fragment each of the three literals would expand beyond twenty characters.
		string references = "{{@bad}}{{@ten}}{{@ten}}";
		string source = Lines(HEADER, "fragment bad `(`", "fragment ten `xxxxxxxxxx`", "fragment more `" + references + "`", "field A `" + references + "`", "field F `y`", "state S", "  match `{{F}}`", "  match `{{A}}`", "  match `" + references + "`", "  match `{{@more}}`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 20 }), Error("TX0706 2:14"));
	}

	/// <summary>A field pattern may use one fragment more than once: a fragment captures nothing.</summary>
	[Fact]
	public void Parse_FieldUsingAFragmentTwice_IsValid()
	{
		// Arrange
		string source = Lines(HEADER, "fragment d `\\d`", "field F `{{@d}}-{{@d}}`", "state S", "  match `{{F}}$` then emit");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("(?:\\d)-(?:\\d)", template.Fields[0].Pattern);
		Assert.Equal("F=1-2", Records(source, "1-2\n"));
	}

	/// <summary>The expanded-length limit applies to a fragment declaration itself, and a fragment of exactly the limit is accepted.</summary>
	[Fact]
	public void Parse_FragmentLength_IsCheckedAtTheDeclaration()
	{
		// Arrange: b expands to (?:xxxx), 8 characters; the rule to (?<F>y), 7 characters.
		string source = Lines(HEADER, "fragment a `xxxx`", "fragment b `{{@a}}`", "field F `y`", "state S", "  match `{{F}}`");

		// Act & Assert
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 }), Warning("TX0710 3:10"));
		AssertFindings(source, Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 7 }), Warning("TX0710 3:10"), Error("TX0303 3:12"));
	}

	/// <summary>
	/// The expanded length is computed in 64-bit arithmetic: the 28th fragment of the doubling chain expands to more characters than a
	/// 32-bit integer holds, and it is refused even when the limit is the largest such integer. No field or rule uses the chain, so
	/// nothing is built.
	/// </summary>
	[Fact]
	public void Parse_ExpansionBeyondThirtyTwoBits_IsRefused()
	{
		// Arrange: fragment n expands to 18 * 2^n - 8 characters.
		List<string> lines = [.. DoublingFragments(27), "field OK `y`", "state S", "  match `{{OK}}`"];

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(Lines([.. lines]), Limited(TemplateLimits.Default with { MaxExpandedPatternChars = int.MaxValue }));

		// Assert
		Assert.Equal(["TX0710 29:10 Warning", "TX0303 29:14 Error"], Findings(result));
		Assert.Equal(
			"The pattern has 2415919096 characters after fragments and field patterns are inserted; the limit is 2147483647.",
			Single(result, "TX0303").Message);
	}

	/// <summary>
	/// The expanded body of an accepted fragment is not kept or built: two thousand fragments, each wrapping the one before it around
	/// four thousand characters, would need more than sixty million bytes for their bodies.
	/// </summary>
	[Fact]
	public void Parse_AcceptedFragments_BuildNoBodies()
	{
		// Arrange
		List<string> lines = [HEADER, "fragment f0 `" + new string('a', 4000) + "`"];
		for (int i = 1; i <= 2000; i++)
		{
			lines.Add("fragment f" + Inv(i) + " `{{@f" + Inv(i - 1) + "}}`");
		}

		lines.Add("field OK `y`");
		lines.Add("state S");
		lines.Add("  match `{{OK}}`");
		string source = Lines([.. lines]);
		_ = TextExtractTemplate.Parse(source);
		long before = GC.GetAllocatedBytesForCurrentThread();

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		// Assert: only the last fragment is unused.
		Assert.Equal(["TX0710 2002:10 Warning"], Findings(result));
		Assert.True(allocated < 30_000_000, "Reading allocated " + allocated.ToString(CultureInfo.InvariantCulture) + " bytes.");
	}

	/// <summary>
	/// The expansion is iterative: a chain of five thousand fragments is read on a thread with a stack of 256 KB, which a walk that
	/// calls itself once per level does not fit in.
	/// </summary>
	[Fact]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The failure of the worker thread is reported by the test.")]
	public void Parse_DeepChain_ExpandsOnASmallStack()
	{
		// Arrange
		const int DEPTH = 5000;
		List<string> lines = [HEADER, "fragment f0 `x`"];
		for (int i = 1; i < DEPTH; i++)
		{
			lines.Add("fragment f" + Inv(i) + " `{{@f" + Inv(i - 1) + "}}`");
		}

		lines.Add("field A `{{@f" + Inv(DEPTH - 1) + "}}`");
		lines.Add("state S");
		lines.Add("  match `{{A}}$` then emit");
		string source = Lines([.. lines]);
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 1_000_000 });
		TemplateParseResult? result = null;
		Exception? failure = null;
		Thread thread = new(
			() =>
			{
				try
				{
					result = TextExtractTemplate.Parse(source, options);
				}
				catch (Exception exception)
				{
					failure = exception;
				}
			},
			256 * 1024)
		{
			IsBackground = true,
		};

		// Act
		thread.Start();
		bool finished = thread.Join(TimeSpan.FromSeconds(60));

		// Assert
		Assert.True(finished, "Reading did not finish in time.");
		Assert.Null(failure);
		Assert.NotNull(result?.Template);
		Assert.Equal(1 + (4 * DEPTH), result.Template.Fields[0].Pattern.Length);
	}

	// The header, a fragment of ten characters and the fragments up to the given one, each made of two references to the one before it.
	private static List<string> DoublingFragments(int last)
	{
		List<string> lines = [HEADER, "fragment f0 `aaaaaaaaaa`"];
		for (int i = 1; i <= last; i++)
		{
			lines.Add("fragment f" + Inv(i) + " `{{@f" + Inv(i - 1) + "}}{{@f" + Inv(i - 1) + "}}`");
		}

		return lines;
	}

	private static string DoublingChain(int last)
	{
		List<string> lines = DoublingFragments(last);
		lines.Add("field A `{{@f" + Inv(last) + "}}`");
		lines.Add("state S");
		lines.Add("  match `{{A}}`");
		return Lines([.. lines]);
	}
}
