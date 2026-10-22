// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="TicketDerivedFields"/>: the text steps of a derived field, the step checks the validator relies on, and the empty-value rule.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDerivedFieldsTests
{
	private static readonly string[] _lines =
	[
		"Disk full on db01",
		"Sent from my iPhone",
		"  Regards, Bob",
		"ERROR code: E42",
		"please ignore: unsubscribe here",
	];

	private static readonly string _text = string.Join("\r\n", _lines);

	private static string Kept(string indexes)
	{
		ArgumentNullException.ThrowIfNull(indexes);
		return string.Join('\n', indexes.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(index => _lines[int.Parse(index, CultureInfo.InvariantCulture) - 1]));
	}

	private static TicketTextStepV1 Step(TicketTextOp op, string? pattern = null, TicketLineMatchMode? mode = null, string? options = null, string? replacement = null, int? group = null)
		=> new(op) { Pattern = pattern, Mode = mode, Options = options, Replacement = replacement, Group = group };

	private static Dictionary<string, string?> Record(string? description) => new() { ["description"] = description };

	#region Line filters

	/// <summary>
	/// Verifies that excluding lines works in each match mode, case-insensitively by default, on the trimmed line in a literal mode, and with an options string.
	/// </summary>
	/// <param name="mode">The match mode.</param>
	/// <param name="pattern">The text or regular expression.</param>
	/// <param name="options">The options, or <see langword="null"/>.</param>
	/// <param name="remaining">The numbers of the lines that remain, from 1.</param>
	[Theory]
	[InlineData(TicketLineMatchMode.StartsWith, "Sent from", null, "1,3,4,5")]
	[InlineData(TicketLineMatchMode.StartsWith, "regards", null, "1,2,4,5")]
	[InlineData(TicketLineMatchMode.StartsWith, "regards", "Ordinal", "1,2,3,4,5")]
	[InlineData(TicketLineMatchMode.EndsWith, "bob", null, "1,2,4,5")]
	[InlineData(TicketLineMatchMode.EndsWith, "bob", "Ordinal", "1,2,3,4,5")]
	[InlineData(TicketLineMatchMode.Contains, "UNSUBSCRIBE", null, "1,2,3,4")]
	[InlineData(TicketLineMatchMode.Equals, "sent from my iphone", null, "1,3,4,5")]
	[InlineData(TicketLineMatchMode.Regex, @"^\s*(Sent from|Regards)", null, "1,4,5")]
	public void Run_ExcludeLines_RemovesTheLinesThatMatch(TicketLineMatchMode mode, string pattern, string? options, string remaining)
	{
		// Act
		string result = TicketDerivedFields.Run([Step(TicketTextOp.ExcludeLines, pattern, mode, options)], _text);

		// Assert
		Assert.Equal(Kept(remaining), result);
	}

	/// <summary>
	/// Verifies that including lines works in each match mode.
	/// </summary>
	/// <param name="mode">The match mode.</param>
	/// <param name="pattern">The text or regular expression.</param>
	/// <param name="options">The options, or <see langword="null"/>.</param>
	/// <param name="kept">The numbers of the lines that are kept, from 1.</param>
	[Theory]
	[InlineData(TicketLineMatchMode.StartsWith, "error code", null, "4")]
	[InlineData(TicketLineMatchMode.StartsWith, "error code", "Ordinal", "")]
	[InlineData(TicketLineMatchMode.EndsWith, "e42", null, "4")]
	[InlineData(TicketLineMatchMode.Contains, "ignore", null, "5")]
	[InlineData(TicketLineMatchMode.Equals, "REGARDS, BOB", null, "3")]
	[InlineData(TicketLineMatchMode.Regex, @"\b(db\d+|E\d+)\b", null, "1,4")]
	public void Run_IncludeLines_KeepsOnlyTheLinesThatMatch(TicketLineMatchMode mode, string pattern, string? options, string kept)
	{
		// Act
		string result = TicketDerivedFields.Run([Step(TicketTextOp.IncludeLines, pattern, mode, options)], _text);

		// Assert
		Assert.Equal(Kept(kept), result);
	}

	/// <summary>
	/// Verifies that the steps run in order, each on the result of the one before.
	/// </summary>
	[Fact]
	public void Run_WithSeveralSteps_ChainsThem()
	{
		// Arrange
		TicketTextStepV1[] steps =
		[
			Step(TicketTextOp.ExcludeLines, "Sent from", TicketLineMatchMode.StartsWith),
			Step(TicketTextOp.ExcludeLines, "unsubscribe", TicketLineMatchMode.Contains),
			Step(TicketTextOp.ExcludeLines, "Regards", TicketLineMatchMode.StartsWith),
			new(TicketTextOp.Normalize),
		];

		// Act
		string result = TicketDerivedFields.Run(steps, _text);

		// Assert
		Assert.Equal("disk full on db01 error code: e42", result);
	}

	#endregion

	#region Extract, replace and normalize

	/// <summary>
	/// Verifies that extract returns the first group of the first match, a chosen group, and the empty text when nothing matches.
	/// </summary>
	[Fact]
	public void Run_Extract_ReturnsTheGroupOrTheEmptyText()
	{
		// Act and assert
		Assert.Equal("E42", TicketDerivedFields.Run([Step(TicketTextOp.Extract, @"Error code:\s*(\w+)")], _text));
		Assert.Equal("ERROR code: E42", TicketDerivedFields.Run([Step(TicketTextOp.Extract, @"Error code:\s*(\w+)", group: 0)], _text));
		Assert.Empty(TicketDerivedFields.Run([Step(TicketTextOp.Extract, @"ticket (\d+)")], _text));
	}

	/// <summary>
	/// Verifies that extract-all joins every match with the separator, a new line by default.
	/// </summary>
	[Fact]
	public void Run_ExtractAll_JoinsEveryMatch()
	{
		// Arrange
		const string text = "host=db01 and host=db02 and host=web01";

		// Act and assert
		Assert.Equal("db01\ndb02\nweb01", TicketDerivedFields.Run([new(TicketTextOp.ExtractAll) { Pattern = @"host=(\w+)" }], text));
		Assert.Equal("db01,db02,web01", TicketDerivedFields.Run([new(TicketTextOp.ExtractAll) { Pattern = @"host=(\w+)", Separator = "," }], text));
		Assert.Empty(TicketDerivedFields.Run([new(TicketTextOp.ExtractAll) { Pattern = @"ip=(\S+)" }], text));
	}

	/// <summary>
	/// Verifies that replace rewrites every match, with group references, and that an empty replacement deletes.
	/// </summary>
	[Fact]
	public void Run_Replace_RewritesEveryMatch()
	{
		// Act and assert
		Assert.Equal("code #, code #", TicketDerivedFields.Run([Step(TicketTextOp.Replace, @"\d{3,}", replacement: "#")], "code 1234, code 98765"));
		Assert.Equal("[E42]", TicketDerivedFields.Run([Step(TicketTextOp.Replace, @"^code (\w+)$", replacement: "[$1]")], "code E42"));
		Assert.Equal("ab", TicketDerivedFields.Run([Step(TicketTextOp.Replace, "-", replacement: string.Empty)], "a-b"));
	}

	/// <summary>
	/// Verifies the options of the normalize step: all by default, a named subset, and none.
	/// </summary>
	/// <param name="options">The options.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData(null, "hello world")]
	[InlineData("", "hello world")]
	[InlineData("Trim,CollapseWhitespace,IgnoreCase", "hello world")]
	[InlineData("Trim", "Hello   World")]
	[InlineData("CollapseWhitespace", " Hello World ")]
	[InlineData("IgnoreCase", "  hello   world  ")]
	[InlineData("trim, ignorecase", "hello   world")]
	[InlineData("None", "  Hello   World  ")]
	public void Run_Normalize_AppliesTheNamedNormalizations(string? options, string expected)
	{
		// Act
		string result = TicketDerivedFields.Run([new(TicketTextOp.Normalize) { Options = options }], "  Hello   World  ");

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that a null source is the empty text, for every step.
	/// </summary>
	[Fact]
	public void Run_WithANullSource_IsTheEmptyText()
	{
		// Act and assert
		Assert.Empty(TicketDerivedFields.Run([Step(TicketTextOp.Extract, "(x)")], null));
		Assert.Empty(TicketDerivedFields.Run([Step(TicketTextOp.IncludeLines, "x", TicketLineMatchMode.Contains)], null));
		Assert.Empty(TicketDerivedFields.Run([new(TicketTextOp.Normalize)], null));
	}

	#endregion

	#region Compute

	/// <summary>
	/// Verifies that every derived field is computed from its own source and that a ticket with all values is not skipped.
	/// </summary>
	[Fact]
	public void Compute_WithSeveralFields_ComputesEachFromItsSource()
	{
		// Arrange
		TicketDerivedFieldV1[] fields =
		[
			new("body", "description", [Step(TicketTextOp.ExcludeLines, "Sent from", TicketLineMatchMode.StartsWith)]),
			new("code", "description", [Step(TicketTextOp.Extract, @"Error code:\s*(\w+)")]),
			new("title", "short_description", [new(TicketTextOp.Normalize)]),
		];
		Dictionary<string, string?> record = new() { ["description"] = "Error code: E42\nSent from my iPhone", ["short_description"] = "  Disk   FULL " };

		// Act
		TicketDerivedFields.Outcome outcome = TicketDerivedFields.Compute(fields, record);

		// Assert
		Assert.Equal("Error code: E42", outcome.Values["body"]);
		Assert.Equal("E42", outcome.Values["code"]);
		Assert.Equal("disk full", outcome.Values["title"]);
		Assert.False(outcome.Skipped);
	}

	/// <summary>
	/// Verifies that an empty value skips the ticket by default, and not when the field asks for empty to equal empty.
	/// </summary>
	/// <param name="skipIfEmpty">Whether the field skips a ticket whose value is empty.</param>
	/// <param name="skipped">Whether the ticket is skipped.</param>
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public void Compute_WithAnEmptyValue_SkipsOnlyWhenTheFieldSaysSo(bool skipIfEmpty, bool skipped)
	{
		// Arrange
		TicketDerivedFieldV1 field = new("code", "description", [Step(TicketTextOp.Extract, @"Error code:\s*(\w+)")]) { SkipIfEmpty = skipIfEmpty };

		// Act
		TicketDerivedFields.Outcome outcome = TicketDerivedFields.Compute([field], Record("no code here"));

		// Assert
		Assert.Equal(skipped, outcome.Skipped);
		Assert.Equal(string.Empty, outcome.Values["code"]);
	}

	/// <summary>
	/// Verifies that the default is to skip: an unset flag is the safe one.
	/// </summary>
	[Fact]
	public void Compute_WithTheDefaultFlag_SkipsAnEmptyValue()
	{
		// Arrange
		TicketDerivedFieldV1 field = new("body", "description", [new(TicketTextOp.Normalize)]);

		// Act
		TicketDerivedFields.Outcome outcome = TicketDerivedFields.Compute([field], Record("   "));

		// Assert
		Assert.True(outcome.Skipped);
	}

	/// <summary>
	/// Verifies that one skipping field is enough to skip the ticket, even when another field has a value.
	/// </summary>
	[Fact]
	public void Compute_WithOneEmptyFieldOfTwo_SkipsTheTicket()
	{
		// Arrange
		TicketDerivedFieldV1[] fields =
		[
			new("body", "description", [new(TicketTextOp.Normalize)]),
			new("code", "description", [Step(TicketTextOp.Extract, @"Error code:\s*(\w+)")]),
		];

		// Act
		TicketDerivedFields.Outcome outcome = TicketDerivedFields.Compute(fields, Record("no code"));

		// Assert
		Assert.True(outcome.Skipped);
		Assert.Equal("no code", outcome.Values["body"]);
	}

	/// <summary>
	/// Verifies that a source with a dotted name is read from the flat key the provider returns it under, and that a missing source is the empty text.
	/// </summary>
	[Fact]
	public void Compute_WithADottedSource_ReadsTheFlatKey()
	{
		// Arrange
		TicketDerivedFieldV1 field = new("ci", "cmdb_ci.name", [new(TicketTextOp.Normalize)]) { SkipIfEmpty = false };
		Dictionary<string, string?> record = new() { ["cmdb_ci.name"] = " DB01 " };

		// Act
		TicketDerivedFields.Outcome present = TicketDerivedFields.Compute([field], record);
		TicketDerivedFields.Outcome missing = TicketDerivedFields.Compute([field], new Dictionary<string, string?>());

		// Assert
		Assert.Equal("db01", present.Values["ci"]);
		Assert.Equal(string.Empty, missing.Values["ci"]);
	}

	#endregion

	#region Check

	/// <summary>
	/// Verifies that a step with all the arguments its operation needs is valid.
	/// </summary>
	/// <param name="op">The operation.</param>
	/// <param name="mode">The mode, or <see langword="null"/>.</param>
	/// <param name="pattern">The pattern, or <see langword="null"/>.</param>
	/// <param name="replacement">The replacement, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(TicketTextOp.ExcludeLines, TicketLineMatchMode.StartsWith, "x", null)]
	[InlineData(TicketTextOp.IncludeLines, TicketLineMatchMode.Regex, "^x$", null)]
	[InlineData(TicketTextOp.Extract, null, "(x)", null)]
	[InlineData(TicketTextOp.ExtractAll, null, "(x)", null)]
	[InlineData(TicketTextOp.Replace, null, "x", "")]
	[InlineData(TicketTextOp.Normalize, null, null, null)]
	public void Check_WithTheArgumentsTheOperationNeeds_IsValid(TicketTextOp op, TicketLineMatchMode? mode, string? pattern, string? replacement)
	{
		// Act
		string? error = TicketDerivedFields.Check(new TicketTextStepV1(op) { Mode = mode, Pattern = pattern, Replacement = replacement });

		// Assert
		Assert.Null(error);
	}

	/// <summary>
	/// Verifies that a step that lacks an argument, or has one that does not belong, or has one that cannot be used, is refused with a message that names the operation.
	/// </summary>
	/// <param name="op">The operation.</param>
	/// <param name="mode">The mode, or <see langword="null"/>.</param>
	/// <param name="pattern">The pattern, or <see langword="null"/>.</param>
	/// <param name="replacement">The replacement, or <see langword="null"/>.</param>
	/// <param name="options">The options, or <see langword="null"/>.</param>
	/// <param name="expected">A text the message contains.</param>
	[Theory]
	[InlineData(TicketTextOp.ExcludeLines, null, "x", null, null, "Mode")]
	[InlineData(TicketTextOp.IncludeLines, null, "x", null, null, "Mode")]
	[InlineData(TicketTextOp.ExcludeLines, TicketLineMatchMode.Contains, "", null, null, "ExcludeLines")]
	[InlineData(TicketTextOp.ExcludeLines, TicketLineMatchMode.StartsWith, null, null, null, "ExcludeLines")]
	[InlineData(TicketTextOp.ExcludeLines, TicketLineMatchMode.Contains, "x", null, "Bogus", "ExcludeLines")]
	[InlineData(TicketTextOp.ExcludeLines, TicketLineMatchMode.Regex, "(?<=a)b", null, null, "ExcludeLines")]
	[InlineData(TicketTextOp.Extract, TicketLineMatchMode.Contains, "(x)", null, null, "does not take a Mode")]
	[InlineData(TicketTextOp.Extract, null, "", null, null, "Extract")]
	[InlineData(TicketTextOp.Extract, null, "(x", null, null, "Extract")]
	[InlineData(TicketTextOp.Extract, null, "(?<=a)b", null, null, "Extract")]
	[InlineData(TicketTextOp.Replace, null, "x", null, null, "Replacement")]
	[InlineData(TicketTextOp.Normalize, null, "x", null, null, "no Pattern")]
	[InlineData(TicketTextOp.Normalize, null, null, null, "Shout", "Normalize")]
	[InlineData(TicketTextOp.Normalize, null, null, null, "None,Trim", "cannot be combined")]
	[InlineData((TicketTextOp)99, null, null, null, null, "does not exist")]
	public void Check_WithAnUnusableStep_ReturnsAMessage(TicketTextOp op, TicketLineMatchMode? mode, string? pattern, string? replacement, string? options, string expected)
	{
		// Act
		string? error = TicketDerivedFields.Check(new TicketTextStepV1(op) { Mode = mode, Pattern = pattern, Replacement = replacement, Options = options });

		// Assert
		Assert.NotNull(error);
		Assert.Contains(expected, error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the remaining step checks: an undefined mode, a negative group, and a null separator.
	/// </summary>
	[Fact]
	public void Check_WithAnUndefinedModeANegativeGroupOrANullSeparator_ReturnsAMessage()
	{
		// Act and assert
		Assert.NotNull(TicketDerivedFields.Check(new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = (TicketLineMatchMode)99, Pattern = "x" }));
		Assert.NotNull(TicketDerivedFields.Check(new TicketTextStepV1(TicketTextOp.Extract) { Pattern = "(x)", Group = -1 }));
		Assert.NotNull(TicketDerivedFields.Check(new TicketTextStepV1(TicketTextOp.ExtractAll) { Pattern = "(x)", Separator = null! }));
	}

	#endregion

	#region Mapping and options

	/// <summary>
	/// Verifies that every match mode of the contract maps to the mode of the text transforms with the same name.
	/// </summary>
	[Fact]
	public void ToCore_MapsEveryModeByName()
	{
		// Act and assert
		foreach (TicketLineMatchMode mode in Enum.GetValues<TicketLineMatchMode>())
		{
			Assert.Equal(mode.ToString(), TicketDerivedFields.ToCore(mode).ToString());
		}

		Assert.Throws<ArgumentOutOfRangeException>(() => TicketDerivedFields.ToCore((TicketLineMatchMode)99));
	}

	/// <summary>
	/// Verifies that the normalize options are read into three flags, and that an unknown name is refused without leaving a half-set result.
	/// </summary>
	[Fact]
	public void TryParseNormalizeOptions_ReadsTheNamesAndRefusesTheUnknown()
	{
		// Act and assert
		Assert.Null(TicketDerivedFields.TryParseNormalizeOptions(null, out bool trim, out bool collapse, out bool ignoreCase));
		Assert.True(trim && collapse && ignoreCase);

		Assert.Null(TicketDerivedFields.TryParseNormalizeOptions(" collapsewhitespace ", out trim, out collapse, out ignoreCase));
		Assert.False(trim);
		Assert.True(collapse);
		Assert.False(ignoreCase);

		Assert.Null(TicketDerivedFields.TryParseNormalizeOptions("None", out trim, out collapse, out ignoreCase));
		Assert.False(trim || collapse || ignoreCase);

		Assert.NotNull(TicketDerivedFields.TryParseNormalizeOptions("Trim,Shout", out trim, out collapse, out ignoreCase));
		Assert.True(trim && collapse && ignoreCase);
	}

	#endregion
}
