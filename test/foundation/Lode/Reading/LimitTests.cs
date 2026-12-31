// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of the limits of reading.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LimitTests
{
	/// <summary>Every limit has its default.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-001")]
	public void LodeLimits_ShouldHaveTheDefaultsOfTheTable()
	{
		// Act
		LodeLimits limits = LodeInput.Attempt(() => new LodeLimits());

		// Assert
		Assert.Equal(16777216, limits.MaxDocumentBytes);
		Assert.Equal(67108864L, limits.MaxTotalBytes);
		Assert.Equal(1048576, limits.MaxSchemaBytes);
		Assert.Equal(64, limits.MaxDepth);
		Assert.Equal(512, limits.MaxEvaluationDepth);
		Assert.Equal(1000000, limits.MaxNodes);
		Assert.Equal(4194304, limits.MaxStringBytes);
		Assert.Equal(1024, limits.MaxKeyBytes);
		Assert.Equal(1024, limits.MaxNumberChars);
		Assert.Equal(1000, limits.MaxExpressionOperators);
		Assert.Equal(1000000L, limits.MaxExpressionSteps);
		Assert.Equal(67108864L, limits.MaxComputedBytes);
		Assert.Equal(1024, limits.MaxPatternBytes);
		Assert.Equal(1000, limits.MaxPatternSize);
		Assert.Equal(64, limits.MaxPatterns);
		Assert.Equal(10000000L, limits.MaxValidationSteps);
		Assert.Equal(16, limits.MaxImports);
		Assert.Equal(8, limits.MaxImportDepth);
		Assert.Equal(TimeSpan.FromSeconds(10), limits.ResolveTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), limits.HostTimeout);
		Assert.Equal(100, limits.MaxDiagnostics);
	}

	/// <summary>A limit of zero or less is refused.</summary>
	/// <param name="member">The name of the limit.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-002")]
	[MemberData(nameof(Setters))]
	public void LodeLimits_ShouldRefuseALimitThatIsNotPositive(string member)
	{
		// Arrange
		Func<int, LodeLimits> create = _setters[member];

		// Act and assert
		Assert.Equal(member, Assert.Throws<ArgumentOutOfRangeException>(() => create(0)).ParamName);
		Assert.Equal(member, Assert.Throws<ArgumentOutOfRangeException>(() => create(-1)).ParamName);
	}

	/// <summary>The request defaults are smaller in two limits.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-003")]
	public void Request_ShouldLowerTheDocumentAndValueLimitsOnly()
	{
		// Act
		LodeLimits limits = LodeInput.Attempt(() => LodeLimits.Request);

		// Assert
		Assert.Equal(1048576, limits.MaxDocumentBytes);
		Assert.Equal(67108864L, limits.MaxTotalBytes);
		Assert.Equal(1048576, limits.MaxSchemaBytes);
		Assert.Equal(64, limits.MaxDepth);
		Assert.Equal(512, limits.MaxEvaluationDepth);
		Assert.Equal(100000, limits.MaxNodes);
		Assert.Equal(4194304, limits.MaxStringBytes);
		Assert.Equal(1024, limits.MaxKeyBytes);
		Assert.Equal(1024, limits.MaxNumberChars);
		Assert.Equal(1000, limits.MaxExpressionOperators);
		Assert.Equal(1000000L, limits.MaxExpressionSteps);
		Assert.Equal(67108864L, limits.MaxComputedBytes);
		Assert.Equal(1024, limits.MaxPatternBytes);
		Assert.Equal(1000, limits.MaxPatternSize);
		Assert.Equal(64, limits.MaxPatterns);
		Assert.Equal(10000000L, limits.MaxValidationSteps);
		Assert.Equal(16, limits.MaxImports);
		Assert.Equal(8, limits.MaxImportDepth);
		Assert.Equal(TimeSpan.FromSeconds(10), limits.ResolveTimeout);
		Assert.Equal(TimeSpan.FromSeconds(10), limits.HostTimeout);
		Assert.Equal(100, limits.MaxDiagnostics);
	}

	/// <summary>A size equal to the limit is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-004")]
	[InlineData("a: 12345", "{a: 12345}")]
	public void Read_ShouldReadADocumentOfTheLargestSize(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDocumentBytes = 8 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The size breach has no position.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-004")]
	[InlineData("a: 123456", 0, 0)]
	public void Read_ShouldRefuseADocumentLargerThanTheLimit(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDocumentBytes = 8 } });

		// Assert
		outcome.AssertError("GBLD0010", line, column);
	}

	/// <summary>The size is checked before anything is allocated for the content.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-004")]
	public void Read_ShouldRefuseAHugeDocumentWithoutCopyingIt()
	{
		// Arrange
		byte[] utf8 = new byte[17 * 1024 * 1024];
		utf8.AsSpan().Fill((byte)' ');

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8);

		// Assert
		outcome.AssertError("GBLD0010", 0, 0);
		Assert.InRange(allocated, 0, (1024 * 1024) - 1);
	}

	/// <summary>A depth equal to the limit is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-005")]
	[InlineData("[[1]]", "[[1]]")]
	public void Read_ShouldReadNestingOfTheLargestDepth(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDepth = 2 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Lists, maps, dotted keys, labels and tags all nest.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-005")]
	[InlineData("[[[1]]]", 1, 3)]
	[InlineData("{a: {b: {}}}", 1, 9)]
	[InlineData("a.b.c: 1", 1, 3)]
	[InlineData("a \"x\" \"y\" { }", 1, 3)]
	[InlineData("@t(@t(@t(1)))", 1, 6)]
	public void Read_ShouldRefuseNestingBeyondTheLimit(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDepth = 2 } });

		// Assert
		outcome.AssertError("GBLD0011", line, column);
	}

	/// <summary>A million openers do not overflow the stack or allocate much.</summary>
	/// <param name="opener">The text that opens one level.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-006")]
	[InlineData("[", 65)]
	[InlineData("/*", 129)]
	public void Read_ShouldStopDeepNestingEarly(string opener, int column)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(opener, 1_000_000)));

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8);

		// Assert
		outcome.AssertError("GBLD0011", 1, column);
		Assert.InRange(allocated, 0, (1024 * 1024) - 1);
	}

	/// <summary>A count equal to the limit is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-007")]
	[InlineData("[1, 2, 3]", "[1, 2, 3]")]
	public void Read_ShouldReadTheLargestValueCount(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxNodes = 4 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Removed entries and the root count.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-007")]
	[InlineData("[1, 2, 3, 4]", 1, 11)]
	[InlineData("/- a: [1, 2, 3, 4]\nb: 1", 1, 14)]
	public void Read_ShouldRefuseMoreValuesThanTheLimit(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxNodes = 4 } });

		// Assert
		outcome.AssertError("GBLD0012", line, column);
	}

	/// <summary>A value is counted before its content is checked or made.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-007")]
	public void Read_ShouldCountATagBeforeCheckingItsArgument()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("[@uuid(\"bad\")]", () => new LodeReaderOptions { Limits = new LodeLimits { MaxNodes = 1 } });

		// Assert
		outcome.AssertError("GBLD0012", 1, 2);
	}

	/// <summary>No string is made for a value that is one too many.</summary>
	/// <param name="open">What precedes the text.</param>
	/// <param name="close">What follows it.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-007")]
	[InlineData("[\"", "\"]")]
	[InlineData("[@uri(\"", "\")]")]
	public void Read_ShouldCountAValueBeforeMakingItsString(string open, string close)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(open + new string('x', 2 * 1024 * 1024) + close);

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8, () => new LodeReaderOptions { Limits = new LodeLimits { MaxNodes = 1 } });

		// Assert
		outcome.AssertError("GBLD0012", 1, 2);
		Assert.InRange(allocated, 0, (1024 * 1024) - 1);
	}

	/// <summary>The millionth element is one value too many, as the list counts.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-008")]
	public void Read_ShouldStopAtTheDefaultValueCount()
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes("[" + string.Concat(Enumerable.Repeat("1,", 2_000_000)) + "]");

		// Act
		(LodeReadOutcome outcome, long allocated) = LodeInput.ReadMeasured(utf8);

		// Assert
		outcome.AssertError("GBLD0012", 1, 2 * 1_000_000);
		Assert.InRange(allocated, 0, (256L * 1024 * 1024) - 1);
	}

	/// <summary>Nothing after a breach is read.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-014")]
	[InlineData("a: []\nb: ^", 1, 4)]
	public void Read_ShouldStopAtABreach(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDepth = 1 } });

		// Assert
		outcome.AssertError("GBLD0011", line, column);
	}

	/// <summary>Comment levels are not added to value levels.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-015")]
	[InlineData("a: {} /* /* */ */", "{a: {}}")]
	public void Read_ShouldCountCommentNestingByItself(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDepth = 2 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Comment nesting is bounded by the depth limit.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-015")]
	[InlineData("a: {} /* /* /* */ */ */", 1, 13)]
	public void Read_ShouldRefuseCommentsNestedBeyondTheLimit(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxDepth = 2 } });

		// Assert
		outcome.AssertError("GBLD0011", line, column);
	}

	/// <summary>One entry and the root are two values.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-016")]
	[InlineData("a: 1", "{a: 1}")]
	public void Read_ShouldCountTheRootAsAValue(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Limits = new LodeLimits { MaxNodes = 2 } });

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The second entry is the third value.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-016")]
	public void Read_ShouldRefuseASecondEntryWithTwoValuesAllowed()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("a: 1;b: 2", () => new LodeReaderOptions { Limits = new LodeLimits { MaxNodes = 2 } });

		// Assert
		Assert.Null(outcome.Result.Document);
		Assert.Equal("GBLD0012", Assert.Single(outcome.Diagnostics).Code);
	}

	// The way to set each member; the theory data holds the names, which a test runner can list.
	private static readonly Dictionary<string, Func<int, LodeLimits>> _setters = new(StringComparer.Ordinal)
	{
		{ "MaxDocumentBytes", value => new LodeLimits { MaxDocumentBytes = value } },
		{ "MaxTotalBytes", value => new LodeLimits { MaxTotalBytes = value } },
		{ "MaxSchemaBytes", value => new LodeLimits { MaxSchemaBytes = value } },
		{ "MaxDepth", value => new LodeLimits { MaxDepth = value } },
		{ "MaxEvaluationDepth", value => new LodeLimits { MaxEvaluationDepth = value } },
		{ "MaxNodes", value => new LodeLimits { MaxNodes = value } },
		{ "MaxStringBytes", value => new LodeLimits { MaxStringBytes = value } },
		{ "MaxKeyBytes", value => new LodeLimits { MaxKeyBytes = value } },
		{ "MaxNumberChars", value => new LodeLimits { MaxNumberChars = value } },
		{ "MaxExpressionOperators", value => new LodeLimits { MaxExpressionOperators = value } },
		{ "MaxExpressionSteps", value => new LodeLimits { MaxExpressionSteps = value } },
		{ "MaxComputedBytes", value => new LodeLimits { MaxComputedBytes = value } },
		{ "MaxPatternBytes", value => new LodeLimits { MaxPatternBytes = value } },
		{ "MaxPatternSize", value => new LodeLimits { MaxPatternSize = value } },
		{ "MaxPatterns", value => new LodeLimits { MaxPatterns = value } },
		{ "MaxValidationSteps", value => new LodeLimits { MaxValidationSteps = value } },
		{ "MaxImports", value => new LodeLimits { MaxImports = value } },
		{ "MaxImportDepth", value => new LodeLimits { MaxImportDepth = value } },
		{ "ResolveTimeout", value => new LodeLimits { ResolveTimeout = TimeSpan.FromSeconds(value) } },
		{ "HostTimeout", value => new LodeLimits { HostTimeout = TimeSpan.FromSeconds(value) } },
		{ "MaxDiagnostics", value => new LodeLimits { MaxDiagnostics = value } },
	};

	/// <summary>Gets the names of the members with a limit.</summary>
	/// <value>One name for each member.</value>
	public static TheoryData<string> Setters => [.. _setters.Keys];
}
