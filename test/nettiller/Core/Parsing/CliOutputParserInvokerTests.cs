// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the one loop that calls an <see cref="ICliOutputParser"/> for the platforms of a device type, in order, until one of them gives records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CliOutputParserInvokerTests
{
	private static readonly ParsedRecord _record = new(
		new Dictionary<string, string> { ["version"] = "16.9" },
		new Dictionary<string, IReadOnlyList<string>>());

	private static ParseOutcome Parsed() => new(ParseStatus.Parsed, [_record]);

	private static ParseOutcome Outcome(ParseStatus status, string? detail = null) => new(status, [], detail);

	/// <summary>
	/// Verifies that a list of one platform makes one call and returns what the parser answered, whatever it was.
	/// </summary>
	/// <param name="status">The status of the answer.</param>
	[Theory]
	[InlineData(ParseStatus.Parsed)]
	[InlineData(ParseStatus.Failed)]
	[InlineData(ParseStatus.TemplateNotFound)]
	public void TryParse_WithOnePlatform_MakesOneCall(ParseStatus status)
	{
		// Arrange
		ParseOutcome answer = Outcome(status, "detail");
		RecordingParser parser = new(_ => answer);

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["cisco_ios"], "show version", "output", "router", null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(answer, outcome);
		_ = Assert.Single(parser.Calls);
	}

	/// <summary>
	/// Verifies that the next platform is asked after every outcome that holds no records: a missing template, a template that failed, a parse without records and an empty one.
	/// </summary>
	/// <param name="status">The status of the first answer.</param>
	[Theory]
	[InlineData(ParseStatus.TemplateNotFound)]
	[InlineData(ParseStatus.Failed)]
	[InlineData(ParseStatus.Parsed)]
	[InlineData(ParseStatus.Empty)]
	public void TryParse_WhenTheFirstOutcomeHoldsNoRecords_AsksTheNextPlatformAndReturnsItsOutcome(ParseStatus status)
	{
		// Arrange
		ParseOutcome second = Parsed();
		RecordingParser parser = new(call => call.Platform == "cisco_ios" ? second : Outcome(status));

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["cisco_xe", "cisco_ios"], "show version", "output", "router", null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(second, outcome);
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that the loop stops at the first outcome with records, so the later platforms are not asked.
	/// </summary>
	[Fact]
	public void TryParse_WhenAnOutcomeHoldsRecords_DoesNotAskTheLaterPlatforms()
	{
		// Arrange
		RecordingParser parser = new(call => call.Platform == "b" ? Parsed() : Outcome(ParseStatus.TemplateNotFound));

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["a", "b", "c"], "show version", "output", null, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["a", "b"], parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that the outcome of the last attempt is the one returned when no platform gives records, so the error text is the one of the last template that was tried.
	/// </summary>
	[Fact]
	public void TryParse_WhenNoPlatformGivesRecords_ReturnsTheOutcomeOfTheLastAttempt()
	{
		// Arrange
		RecordingParser parser = new(call => Outcome(ParseStatus.Failed, "detail from " + call.Platform));

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["huawei_vrpv8", "huawei_vrp"], "display version", "output", null, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("detail from huawei_vrp", outcome.Error);
		Assert.Equal(["huawei_vrpv8", "huawei_vrp"], parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies which answer is reported when no platform gives records: the first empty one, and without an empty one the last. The error of each answer names its place in the list.
	/// </summary>
	/// <param name="statuses">The statuses the platforms answer with, in order, separated by commas.</param>
	/// <param name="reported">The place of the answer that is reported.</param>
	[Theory]
	[InlineData("Empty,Failed", 0)]
	[InlineData("Empty,TemplateNotFound,Failed", 0)]
	[InlineData("Failed,Empty,Failed", 1)]
	[InlineData("Failed,Empty", 1)]
	[InlineData("Empty,Empty", 0)]
	[InlineData("Empty,Empty,Failed", 0)]
	[InlineData("Failed,Empty,Empty", 1)]
	[InlineData("TemplateNotFound,Failed", 1)]
	public void TryParse_WhenNoPlatformGivesRecords_ReportsTheFirstEmptyOutcomeElseTheLast(string statuses, int reported)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(statuses);
		ParseStatus[] answers = [.. statuses.Split(',').Select(Enum.Parse<ParseStatus>)];
		string[] platforms = [.. Enumerable.Range(0, answers.Length).Select(static index => "p" + index.ToString(CultureInfo.InvariantCulture))];
		RecordingParser parser = new(call =>
		{
			int place = Array.IndexOf(platforms, call.Platform);
			return Outcome(answers[place], call.Platform);
		});

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, platforms, "show version", "output", null, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(platforms[reported], outcome.Error);
		Assert.Equal(platforms, parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that records of a later platform win over an empty answer of an earlier one, and that the platforms after them are not asked.
	/// </summary>
	[Fact]
	public void TryParse_WhenALaterPlatformGivesRecordsAfterAnEmptyOne_ReturnsTheRecords()
	{
		// Arrange
		ParseOutcome records = Parsed();
		RecordingParser parser = new(call => call.Platform == "b" ? records : Outcome(ParseStatus.Empty));

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["a", "b", "c"], "show version", "output", null, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(records, outcome);
		Assert.Equal(["a", "b"], parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that every call carries the command, the output and the host name, and that only the first one carries the template name that was given.
	/// </summary>
	[Fact]
	public void TryParse_PassesTheCommandTheOutputAndTheHostnameToEveryCall()
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));

		// Act
		_ = CliOutputParserInvoker.TryParse(parser, ["a", "b"], "show version", "the output", "edge-1", " ", TestContext.Current.CancellationToken);

		// Assert
		Assert.All(parser.Calls, static call => Assert.Equal(("show version", "the output", "edge-1"), (call.Command, call.Output, call.Hostname)));
		Assert.Equal([" ", null], parser.Calls.Select(static call => call.TemplateName));
	}

	/// <summary>
	/// Verifies that a named template makes one call with the name, whatever the answer was: the platforms are for the lookup by platform and command only.
	/// </summary>
	[Fact]
	public void TryParse_WithATemplateName_MakesOneCallWithTheName()
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["cisco_xe", "cisco_ios"], "show version", "output", null, "mine", TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		(string platform, _, _, _, string? template) = Assert.Single(parser.Calls);
		Assert.Equal("cisco_xe", platform);
		Assert.Equal("mine", template);
	}

	/// <summary>
	/// Verifies that a template name that is empty or white space names nothing, so the platforms are walked as without a name.
	/// </summary>
	/// <param name="templateName">The blank name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void TryParse_WithABlankTemplateName_WalksThePlatforms(string templateName)
	{
		// Arrange
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));

		// Act
		_ = CliOutputParserInvoker.TryParse(parser, ["cisco_xe", "cisco_ios"], "show version", "output", null, templateName, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["cisco_xe", "cisco_ios"], parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that an empty list asks nothing and reports a missing template.
	/// </summary>
	[Fact]
	public void TryParse_WithoutPlatforms_ReportsAMissingTemplateWithoutCallingTheParser()
	{
		// Arrange
		RecordingParser parser = new(_ => Parsed());

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, [], "show version", "output", null, null, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(parser.Calls);
	}

	/// <summary>
	/// Verifies which outcomes count as records: only a parsed outcome with at least one record.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="records">The number of records.</param>
	/// <param name="expected">Whether the outcome is structured.</param>
	[Theory]
	[InlineData(ParseStatus.Parsed, 1, true)]
	[InlineData(ParseStatus.Parsed, 0, false)]
	[InlineData(ParseStatus.Failed, 1, false)]
	[InlineData(ParseStatus.TemplateNotFound, 0, false)]
	[InlineData(ParseStatus.Empty, 0, false)]
	[InlineData(ParseStatus.Empty, 1, false)]
	public void IsStructured_RequiresAParsedOutcomeWithRecords(ParseStatus status, int records, bool expected)
	{
		// Arrange
		ParseOutcome outcome = new(status, [.. Enumerable.Repeat(_record, records)]);

		// Act
		bool structured = CliOutputParserInvoker.IsStructured(outcome);

		// Assert
		Assert.Equal(expected, structured);
	}

	/// <summary>
	/// Verifies that every call gets the token of the caller, the one call of a named template included.
	/// </summary>
	/// <param name="templateName">The template name, or <see langword="null"/> to walk the platforms.</param>
	/// <param name="calls">The number of calls.</param>
	[Theory]
	[InlineData(null, 2)]
	[InlineData("mine", 1)]
	public void TryParse_HandsTheTokenToEveryCall(string? templateName, int calls)
	{
		// Arrange
		using CancellationTokenSource caller = new();
		CancellationToken token = caller.Token;
		RecordingParser parser = new(_ => Outcome(ParseStatus.TemplateNotFound));

		// Act
		_ = CliOutputParserInvoker.TryParse(parser, ["a", "b"], "show version", "output", null, templateName, token);

		// Assert
		Assert.Equal(calls, parser.Tokens.Count);
		Assert.All(parser.Tokens, received => Assert.Equal(token, received));
	}

	/// <summary>
	/// Verifies that a caller who cancels while a platform without records is parsed is not made to wait for the next platform, and that the cancellation is thrown and is not an outcome.
	/// </summary>
	[Fact]
	public void TryParse_CancelledDuringAnAttemptWithoutRecords_DoesNotAskTheNextPlatform()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		CancellationToken token = caller.Token;
		RecordingParser parser = new(_ =>
		{
			caller.Cancel();
			return Outcome(ParseStatus.TemplateNotFound);
		});

		// Act
		OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => CliOutputParserInvoker.TryParse(parser, ["cisco_xe", "cisco_ios"], "show version", "output", null, null, token));

		// Assert
		Assert.Equal(token, exception.CancellationToken);
		Assert.Equal(["cisco_xe"], parser.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that the token is observed between attempts only: records that were already read are returned when the caller cancels during the attempt that read them.
	/// </summary>
	[Fact]
	public void TryParse_CancelledDuringTheAttemptThatGivesRecords_ReturnsThem()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		CancellationToken token = caller.Token;
		RecordingParser parser = new(_ =>
		{
			caller.Cancel();
			return Parsed();
		});

		// Act
		ParseOutcome outcome = CliOutputParserInvoker.TryParse(parser, ["cisco_xe", "cisco_ios"], "show version", "output", null, null, token);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		_ = Assert.Single(parser.Calls);
	}

	private sealed record ParserCall(string Platform, string Command, string Output, string? Hostname, string? TemplateName);

	private sealed class RecordingParser(Func<ParserCall, ParseOutcome> respond) : ICliOutputParser
	{
		public List<ParserCall> Calls { get; } = [];

		public List<CancellationToken> Tokens { get; } = [];

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			ParserCall call = new(platform, command, rawOutput, hostname, templateName);
			Calls.Add(call);
			Tokens.Add(cancellationToken);
			return respond(call);
		}
	}
}
