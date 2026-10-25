// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="NetTillerOutputPolicy"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOutputPolicyTests
{
	#region FitBatchBudget

	private static DeviceCommandResultV2 Result(string? output, bool truncated = false)
		=> new("show x", output, "r1#", truncated, null, "Boom", "diagnostic", TimeSpan.FromSeconds(1));

	/// <summary>
	/// Verifies how an output is fitted into the budget that is left, and what the budget is afterwards.
	/// </summary>
	/// <param name="output">The command output.</param>
	/// <param name="budget">The characters left.</param>
	/// <param name="expectedOutput">The expected returned output.</param>
	/// <param name="expectedTruncated">The expected truncation flag.</param>
	/// <param name="expectedBudget">The expected characters left afterwards.</param>
	[Theory]
	[InlineData("hello", 10, "hello", false, 5)]
	[InlineData("hello", 5, "hello", false, 0)]
	[InlineData("hello world", 5, "hello", true, 0)]
	[InlineData("hello world", 1, "h", true, 0)]
	[InlineData("hello", 0, "", true, 0)]
	[InlineData("hello", -3, "", true, -3)]
	[InlineData("", 0, "", false, 0)]
	[InlineData("", 7, "", false, 7)]
	[InlineData(null, 0, null, false, 0)]
	[InlineData(null, 7, null, false, 7)]
	public void FitBatchBudget_Output_IsCutOrDroppedOnlyWhenTheBudgetIsSpent(string? output, int budget, string? expectedOutput, bool expectedTruncated, int expectedBudget)
	{
		// Arrange
		DeviceCommandResultV2 result = Result(output);
		int remaining = budget;

		// Act
		DeviceCommandResultV2 fitted = NetTillerOutputPolicy.FitBatchBudget(result, ref remaining);

		// Assert
		Assert.Equal(expectedOutput, fitted.Output);
		Assert.Equal(expectedTruncated, fitted.OutputTruncated);
		Assert.Equal(expectedBudget, remaining);
	}

	/// <summary>
	/// Verifies that only the returned text changes: status, error, prompt, and duration survive, and an earlier truncation flag is kept.
	/// </summary>
	[Fact]
	public void FitBatchBudget_WhenDropping_KeepsTheStatusAndAnEarlierTruncationFlag()
	{
		// Arrange
		DeviceCommandResultV2 result = Result("hello", truncated: true);
		int remaining = 0;

		// Act
		DeviceCommandResultV2 fitted = NetTillerOutputPolicy.FitBatchBudget(result, ref remaining);

		// Assert
		Assert.Equal(string.Empty, fitted.Output);
		Assert.True(fitted.OutputTruncated);
		Assert.Equal("Boom", fitted.ErrorCode);
		Assert.Equal("diagnostic", fitted.Error);
		Assert.Equal("r1#", fitted.Prompt);
		Assert.Equal(TimeSpan.FromSeconds(1), fitted.Duration);
	}

	/// <summary>
	/// Verifies that a cut never splits a surrogate pair.
	/// </summary>
	[Fact]
	public void FitBatchBudget_CutInsideASurrogatePair_KeepsThePairWhole()
	{
		// Arrange
		DeviceCommandResultV2 result = Result("ab\U0001F600cd");
		int remaining = 3;

		// Act
		DeviceCommandResultV2 fitted = NetTillerOutputPolicy.FitBatchBudget(result, ref remaining);

		// Assert
		Assert.Equal("ab", fitted.Output);
		Assert.True(fitted.OutputTruncated);
		Assert.Equal(0, remaining);
	}

	/// <summary>
	/// Verifies the argument guard.
	/// </summary>
	[Fact]
	public void FitBatchBudget_NullResult_Throws()
	{
		// Arrange
		int remaining = 1;

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerOutputPolicy.FitBatchBudget(null!, ref remaining));
	}

	#endregion

	#region Cap

	/// <summary>
	/// Verifies that text within the limit is returned unchanged.
	/// </summary>
	[Fact]
	public void Cap_WithinLimit_ReturnsUnchanged()
	{
		// Act
		(string? value, bool truncated) = NetTillerOutputPolicy.Cap("hello", 5);

		// Assert
		Assert.Equal("hello", value);
		Assert.False(truncated);
	}

	/// <summary>
	/// Verifies that text over the limit is truncated and flagged.
	/// </summary>
	[Fact]
	public void Cap_OverLimit_TruncatesAndFlags()
	{
		// Act
		(string? value, bool truncated) = NetTillerOutputPolicy.Cap("hello world", 5);

		// Assert
		Assert.Equal("hello", value);
		Assert.True(truncated);
	}

	/// <summary>
	/// Verifies that a truncation point inside a surrogate pair drops the whole pair.
	/// </summary>
	[Fact]
	public void Cap_InsideSurrogatePair_DoesNotSplitIt()
	{
		// Arrange
		const string TEXT = "ab\U0001F600cd";

		// Act
		(string? value, bool truncated) = NetTillerOutputPolicy.Cap(TEXT, 3);

		// Assert
		Assert.Equal("ab", value);
		Assert.True(truncated);
	}

	/// <summary>
	/// Verifies the null and non-positive-limit edge cases.
	/// </summary>
	[Fact]
	public void Cap_EdgeCases()
	{
		// Act and Assert
		Assert.Equal((null, false), NetTillerOutputPolicy.Cap(null, 10));
		Assert.Equal((string.Empty, true), NetTillerOutputPolicy.Cap("x", 0));
		Assert.Equal((string.Empty, false), NetTillerOutputPolicy.Cap(string.Empty, 0));
	}

	#endregion

	#region Bound

	/// <summary>
	/// Verifies that line breaks are collapsed.
	/// </summary>
	[Fact]
	public void Bound_CollapsesLineBreaks()
	{
		// Act
		string result = NetTillerOutputPolicy.Bound("a\r\nb\nc\rd", 100);

		// Assert
		Assert.Equal("a b c d", result);
	}

	/// <summary>
	/// Verifies that every control character is neutralized, not only line breaks: each C0 control (NUL, BEL, ESC, tab, CR, LF, and the rest), DEL, and
	/// each C1 control (which include the one-character CSI, OSC and NEL) becomes one space, with the text around it untouched.
	/// </summary>
	[Fact]
	public void Bound_EveryC0AndC1ControlCharacter_BecomesASpace()
	{
		// Arrange
		IEnumerable<int> controls = Enumerable.Range(0, 0x20).Concat(Enumerable.Range(0x7f, 0x21));

		foreach (int code in controls)
		{
			// Act
			string result = NetTillerOutputPolicy.Bound($"a{(char)code}b", 100);

			// Assert
			Assert.True(result == "a b", $"U+{code:X4} was not neutralized: '{result}'.");
		}
	}

	/// <summary>
	/// Verifies the escape and operating-system-command sequences a device could print: the ESC (and BEL, and the C1 forms) are gone, so a terminal or a log
	/// viewer has nothing to interpret, and the rest of the text stays readable.
	/// </summary>
	/// <param name="input">The device-derived text.</param>
	/// <param name="expected">The bounded message.</param>
	[Theory]
	[InlineData("\u001b[31mError\u001b[0m", " [31mError [0m")]
	[InlineData("\u001b]0;evil title\u0007% Invalid input", " ]0;evil title % Invalid input")]
	[InlineData("\u001b]52;c;c2VjcmV0\u001b\\rest", " ]52;c;c2VjcmV0 \\rest")]
	[InlineData("a\u009b31mb\u009d0;t\u0007", "a 31mb 0;t ")]
	[InlineData("nul\0inside", "nul inside")]
	[InlineData("bell\u0007", "bell ")]
	[InlineData("tab\tseparated", "tab separated")]
	[InlineData("\u0085next\u2028line\u2029para", " next line para")]
	public void Bound_EscapeAndOscSequences_LoseTheirControlCharacters(string input, string expected)
	{
		// Act
		string result = NetTillerOutputPolicy.Bound(input, 100);

		// Assert
		Assert.Equal(expected, result);
		Assert.DoesNotContain(result, static character => char.IsControl(character) || character is '\u2028' or '\u2029');
	}

	/// <summary>
	/// Verifies the line break rules: a CR LF pair is one space, a lone CR or LF is one space, and LF CR is two.
	/// </summary>
	[Fact]
	public void Bound_LineBreaks_CollapseByPair()
	{
		// Act and Assert
		Assert.Equal("a b", NetTillerOutputPolicy.Bound("a\r\nb", 100));
		Assert.Equal("a  b", NetTillerOutputPolicy.Bound("a\n\rb", 100));
		Assert.Equal("a  b", NetTillerOutputPolicy.Bound("a\r\r\nb", 100));
		Assert.Equal(" ", NetTillerOutputPolicy.Bound("\r\n", 100));
	}

	/// <summary>
	/// Verifies that printable text is returned as it is, including text outside ASCII and a surrogate pair, and that the same instance comes back when
	/// there is nothing to change.
	/// </summary>
	[Fact]
	public void Bound_PrintableText_IsUnchanged()
	{
		// Arrange
		string text = "% Invalid input at '^' marker: caf\u00e9 \u65e5\u672c\u8a9e \ud83d\ude00";

		// Act
		string result = NetTillerOutputPolicy.Bound(text, 100);

		// Assert
		Assert.Same(text, result);
	}

	/// <summary>
	/// Verifies that neutralizing never lengthens the text and that the bound still holds when the text is full of control characters: the result is at most
	/// the limit and ends in an ellipsis when it was shortened.
	/// </summary>
	[Fact]
	public void Bound_ManyControlCharacters_StaysWithinTheLimit()
	{
		// Arrange
		string text = string.Concat(Enumerable.Repeat("\u001b[2J\r\n", 500));

		// Act
		string result = NetTillerOutputPolicy.Bound(text, 50);

		// Assert
		Assert.Equal(50, result.Length);
		Assert.EndsWith("...", result, StringComparison.Ordinal);
		Assert.DoesNotContain(result, static character => char.IsControl(character));
	}

	/// <summary>
	/// Verifies that long text is shortened to the limit with an ellipsis.
	/// </summary>
	[Fact]
	public void Bound_LongText_EndsWithEllipsisWithinLimit()
	{
		// Act
		string result = NetTillerOutputPolicy.Bound(new string('x', 100), 20);

		// Assert
		Assert.Equal(20, result.Length);
		Assert.EndsWith("...", result, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that null and empty input yield an empty string.
	/// </summary>
	[Fact]
	public void Bound_NullOrEmpty_ReturnsEmpty()
	{
		// Act and Assert
		Assert.Equal(string.Empty, NetTillerOutputPolicy.Bound(null, 10));
		Assert.Equal(string.Empty, NetTillerOutputPolicy.Bound(string.Empty, 10));
	}

	#endregion
}
