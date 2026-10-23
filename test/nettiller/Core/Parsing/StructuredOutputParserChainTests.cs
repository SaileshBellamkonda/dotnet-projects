// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="StructuredOutputParserChain"/>: the order of the parsers, the fall-through, the failures as data, the bounds, and the rule that no outcome carries device text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredOutputParserChainTests
{
	/// <summary>A line of device output that must never come back out of the chain, with a secret in it.</summary>
	private const string DEVICE_LINE = "Hostname core-sw-91 serial FOC1234ABCD password hunter2";

	private readonly ManualTimeProvider _time = new();

	private static StructuredParseOutcome Parse(StructuredOutputParserChain chain, string output = "output") =>
		chain.TryParse("cisco_ios", "show version", output, cancellationToken: TestContext.Current.CancellationToken);

	private static string Parser(StructuredParseOutcome outcome) => outcome.Node!["parser"]!.GetValue<string>();

	#region Order

	[Fact]
	public void TryParse_ParsersOfDifferentPriority_AreAskedLowestFirstAndTheFirstDocumentWins()
	{
		// Arrange
		FakeStructuredParser adapter = FakeStructuredParser.Parsing("adapter", 1000);
		FakeStructuredParser template = FakeStructuredParser.Parsing("template", 200);
		FakeStructuredParser command = FakeStructuredParser.Parsing("command", 100);
		StructuredOutputParserChain chain = new([adapter, template, command]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Equal("command", Parser(outcome));
		Assert.Single(command.Calls);
		Assert.Empty(template.Calls);
		Assert.Empty(adapter.Calls);
	}

	[Fact]
	public void Parsers_Ordered_AreListedLowestPriorityFirstWithEqualPrioritiesInRegistrationOrder()
	{
		// Arrange
		FakeStructuredParser late = FakeStructuredParser.Parsing("late", 1000);
		FakeStructuredParser firstEqual = FakeStructuredParser.Parsing("first", 200);
		FakeStructuredParser secondEqual = FakeStructuredParser.Parsing("second", 200);
		FakeStructuredParser early = FakeStructuredParser.Parsing("early", 100);

		// Act
		StructuredOutputParserChain chain = new([late, firstEqual, secondEqual, early]);

		// Assert
		Assert.Equal(["early", "first", "second", "late"], chain.Parsers.Select(static parser => parser.Name));
	}

	[Fact]
	public void TryParse_EqualPriorities_AskTheEarlierRegisteredParserFirst()
	{
		// Arrange
		FakeStructuredParser first = FakeStructuredParser.Parsing("first", 200);
		FakeStructuredParser second = FakeStructuredParser.Parsing("second", 200);
		StructuredOutputParserChain chain = new([first, second]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("first", Parser(outcome));
		Assert.Empty(second.Calls);
	}

	[Fact]
	public void TryParse_PassesTheArgumentsToTheParser()
	{
		// Arrange
		FakeStructuredParser parser = FakeStructuredParser.Parsing("p", 200);
		StructuredOutputParserChain chain = new([parser]);
		using CancellationTokenSource caller = new();

		// Act
		_ = chain.TryParse("juniper_junos", "show interfaces", "the output", "edge-1", "my.template", caller.Token);

		// Assert
		FakeStructuredParser.Call call = Assert.Single(parser.Calls);
		Assert.Equal(("juniper_junos", "show interfaces", "the output", "edge-1", "my.template"), (call.Platform, call.Command, call.RawOutput, call.Hostname, call.TemplateName));
	}

	#endregion

	#region Fall-through

	[Fact]
	public void TryParse_ParserThatCoversNothing_FallsThroughToTheNext()
	{
		// Arrange
		FakeStructuredParser uncovering = FakeStructuredParser.Uncovering("uncovering", 100);
		FakeStructuredParser parsing = FakeStructuredParser.Parsing("parsing", 200);
		StructuredOutputParserChain chain = new([uncovering, parsing]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("parsing", Parser(outcome));
		Assert.Single(uncovering.Calls);
	}

	[Fact]
	public void TryParse_ParserThatFails_FallsThroughToTheNext()
	{
		// Arrange
		FakeStructuredParser failing = FakeStructuredParser.Failing("failing", 100);
		FakeStructuredParser parsing = FakeStructuredParser.Parsing("parsing", 200);
		StructuredOutputParserChain chain = new([failing, parsing]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("parsing", Parser(outcome));
		Assert.Single(failing.Calls);
	}

	[Fact]
	public void TryParse_ParserThatThrows_FallsThroughToTheNext()
	{
		// Arrange
		FakeStructuredParser throwing = new("throwing", 100, static _ => throw new InvalidOperationException(DEVICE_LINE));
		FakeStructuredParser parsing = FakeStructuredParser.Parsing("parsing", 200);
		StructuredOutputParserChain chain = new([throwing, parsing]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("parsing", Parser(outcome));
	}

	[Fact]
	public void TryParse_ParserThatReturnsNothing_FallsThroughToTheNext()
	{
		// Arrange
		FakeStructuredParser silent = new("silent", 100, static _ => null!);
		FakeStructuredParser parsing = FakeStructuredParser.Parsing("parsing", 200);
		StructuredOutputParserChain chain = new([silent, parsing]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("parsing", Parser(outcome));
	}

	#endregion

	#region Nothing parsed

	[Fact]
	public void TryParse_NoParserAtAll_IsNotFoundWithTheNoParserReason()
	{
		// Arrange
		StructuredOutputParserChain chain = new([]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Equal(StructuredParseReason.NoParser, outcome.Reason);
		Assert.Null(outcome.Node);
	}

	[Fact]
	public void TryParse_NoParserCoversTheCommand_IsNotFoundWithTheNoMatchReason()
	{
		// Arrange
		StructuredOutputParserChain chain = new([FakeStructuredParser.Uncovering("a", 100), FakeStructuredParser.Uncovering("b", 200)]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Equal(StructuredParseReason.NoMatch, outcome.Reason);
	}

	[Fact]
	public void TryParse_AParserFailedAndNoneParsed_IsFailedWithTheParserFailedReason()
	{
		// Arrange
		StructuredOutputParserChain chain = new([FakeStructuredParser.Uncovering("a", 100), FakeStructuredParser.Failing("b", 200)]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.ParserFailed, outcome.Reason);
	}

	[Fact]
	public void TryParse_AParserThrewAndNoneParsed_IsFailedWithTheParserThrewReason()
	{
		// Arrange
		FakeStructuredParser throwing = new("throwing", 100, static _ => throw new InvalidOperationException(DEVICE_LINE));
		StructuredOutputParserChain chain = new([throwing, FakeStructuredParser.Uncovering("b", 200)]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.ParserThrew, outcome.Reason);
	}

	[Fact]
	public void TryParse_SeveralParsersFailed_ReportsTheReasonOfTheFirstFailure()
	{
		// Arrange
		FakeStructuredParser throwing = new("throwing", 200, static _ => throw new InvalidOperationException("boom"));
		StructuredOutputParserChain chain = new([FakeStructuredParser.Failing("first", 100), throwing]);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseReason.ParserFailed, outcome.Reason);
	}

	[Fact]
	public void TryParse_ParserThatCancelsWithoutAnyoneCancelling_CountsAsAFailureOfThatParser()
	{
		// Arrange
		FakeStructuredParser odd = new("odd", 100, static _ => throw new OperationCanceledException());
		StructuredOutputParserChain chain = new([odd, FakeStructuredParser.Parsing("parsing", 200)], timeProvider: _time);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("parsing", Parser(outcome));
	}

	#endregion

	#region Bounds

	[Fact]
	public void TryParse_OutputOverTheLimit_IsFailedWithoutAskingAnyParser()
	{
		// Arrange
		FakeStructuredParser parser = FakeStructuredParser.Parsing("p", 200);
		StructuredOutputParserChain chain = new([parser], new StructuredParseLimits { MaxInputLength = 10 });

		// Act
		StructuredParseOutcome outcome = Parse(chain, new string('x', 11));

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.InputTooLarge, outcome.Reason);
		Assert.Empty(parser.Calls);
	}

	[Fact]
	public void TryParse_OutputOfExactlyTheLimit_IsParsed()
	{
		// Arrange
		StructuredOutputParserChain chain = new([FakeStructuredParser.Parsing("p", 200)], new StructuredParseLimits { MaxInputLength = 10 });

		// Act
		StructuredParseOutcome outcome = Parse(chain, new string('x', 10));

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
	}

	[Fact]
	public void TryParse_ParserThatUsesUpTheTimeBudget_StopsTheChain()
	{
		// Arrange
		TimeSpan budget = TimeSpan.FromSeconds(5);
		FakeStructuredParser slow = new("slow", 100, call =>
		{
			_time.Advance(budget);
			return StructuredParseOutcome.NotFound();
		});
		FakeStructuredParser next = FakeStructuredParser.Parsing("next", 200);
		StructuredOutputParserChain chain = new([slow, next], new StructuredParseLimits { Timeout = budget }, _time);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.TimedOut, outcome.Reason);
		Assert.Empty(next.Calls);
	}

	[Fact]
	public void TryParse_ParserThatFinishesTheDocumentAfterTheBudget_StillReturnsIt()
	{
		// Arrange
		TimeSpan budget = TimeSpan.FromSeconds(5);
		FakeStructuredParser slow = new("slow", 100, call =>
		{
			_time.Advance(budget * 2);
			return StructuredParseOutcome.Parsed(new JsonObject { ["parser"] = "slow" });
		});
		StructuredOutputParserChain chain = new([slow], new StructuredParseLimits { Timeout = budget }, _time);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
	}

	[Fact]
	public void TryParse_TimeBudgetPassing_CancelsTheTokenOfTheParserAndReportsATimeout()
	{
		// Arrange: a cooperative parser sees the token cancelled once the budget has passed and stops.
		TimeSpan budget = TimeSpan.FromSeconds(5);
		FakeStructuredParser cooperative = new("cooperative", 100, call =>
		{
			_time.Advance(budget);
			call.CancellationToken.ThrowIfCancellationRequested();
			return StructuredParseOutcome.NotFound();
		});
		FakeStructuredParser next = FakeStructuredParser.Parsing("next", 200);
		StructuredOutputParserChain chain = new([cooperative, next], new StructuredParseLimits { Timeout = budget }, _time);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal(StructuredParseReason.TimedOut, outcome.Reason);
		Assert.Empty(next.Calls);
	}

	[Fact]
	public void TryParse_InfiniteTimeout_NeverStopsTheChain()
	{
		// Arrange
		FakeStructuredParser slow = new("slow", 100, call =>
		{
			_time.Advance(TimeSpan.FromDays(30));
			return StructuredParseOutcome.NotFound();
		});
		FakeStructuredParser next = FakeStructuredParser.Parsing("next", 200);
		StructuredOutputParserChain chain = new([slow, next], new StructuredParseLimits { Timeout = Timeout.InfiniteTimeSpan }, _time);

		// Act
		StructuredParseOutcome outcome = Parse(chain);

		// Assert
		Assert.Equal("next", Parser(outcome));
	}

	#endregion

	#region Cancellation and arguments

	[Fact]
	public void TryParse_CancelledByTheCaller_Throws()
	{
		// Arrange
		FakeStructuredParser parser = FakeStructuredParser.Parsing("p", 200);
		StructuredOutputParserChain chain = new([parser]);
		using CancellationTokenSource caller = new();
		caller.Cancel();

		// Act & Assert
		_ = Assert.Throws<OperationCanceledException>(() => chain.TryParse("p", "c", "o", cancellationToken: caller.Token));
		Assert.Empty(parser.Calls);
	}

	[Fact]
	public void TryParse_CancelledByTheCallerWhileAParserRuns_Throws()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		FakeStructuredParser parser = new("p", 100, call =>
		{
			caller.Cancel();
			call.CancellationToken.ThrowIfCancellationRequested();
			return StructuredParseOutcome.NotFound();
		});
		StructuredOutputParserChain chain = new([parser, FakeStructuredParser.Parsing("next", 200)]);

		// Act & Assert
		_ = Assert.Throws<OperationCanceledException>(() => chain.TryParse("p", "c", "o", cancellationToken: caller.Token));
	}

	[Fact]
	public void TryParse_HandsTheParserATokenThatTheCallerCancels()
	{
		// Arrange
		using CancellationTokenSource caller = new();
		bool seenCancelled = false;
		FakeStructuredParser parser = new("p", 200, call =>
		{
			caller.Cancel();
			seenCancelled = call.CancellationToken.IsCancellationRequested;
			return StructuredParseOutcome.NotFound();
		});
		StructuredOutputParserChain chain = new([parser]);

		// Act
		_ = chain.TryParse("p", "c", "o", cancellationToken: caller.Token);

		// Assert
		Assert.True(seenCancelled);
	}

	[Fact]
	public void TryParse_NullArguments_Throw()
	{
		// Arrange
		StructuredOutputParserChain chain = new([]);

		// Act
		ArgumentNullException platform = Assert.Throws<ArgumentNullException>(() => chain.TryParse(null!, "c", "o", cancellationToken: TestContext.Current.CancellationToken));
		ArgumentNullException command = Assert.Throws<ArgumentNullException>(() => chain.TryParse("p", null!, "o", cancellationToken: TestContext.Current.CancellationToken));
		ArgumentNullException output = Assert.Throws<ArgumentNullException>(() => chain.TryParse("p", "c", null!, cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("platform", platform.ParamName);
		Assert.Equal("command", command.ParamName);
		Assert.Equal("rawOutput", output.ParamName);
	}

	[Fact]
	public void Constructor_NullParsers_Throws()
	{
		// Arrange & Act
		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => new StructuredOutputParserChain(null!));

		// Assert
		Assert.Equal("parsers", ex.ParamName);
	}

	[Fact]
	public void Constructor_ANullParser_Throws()
	{
		// Arrange & Act
		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => new StructuredOutputParserChain([FakeStructuredParser.Parsing("p", 200), null!]));

		// Assert
		Assert.Equal("parsers", ex.ParamName);
	}

	#endregion

	#region - no device text in an outcome

	/// <summary>
	/// Verifies, for the parse timeout, that when the parsers use up the time allowed, the outcome is the fixed sentence of the timeout, and nothing the parser saw or said, however sensitive,
	/// comes out of the chain.
	/// </summary>
	[Fact]
	public void ParseTimeout_NoDeviceText()
	{
		// Arrange: a parser that quotes the device line in an exception when it runs out of time, as a template engine does when a rule fails on a line.
		TimeSpan budget = TimeSpan.FromSeconds(5);
		FakeStructuredParser cooperative = new("cooperative", 100, call =>
		{
			_time.Advance(budget);
			try
			{
				call.CancellationToken.ThrowIfCancellationRequested();
			}
			catch (OperationCanceledException ex)
			{
				throw new InvalidOperationException(DEVICE_LINE, ex);
			}

			return StructuredParseOutcome.NotFound();
		});
		StructuredOutputParserChain chain = new([cooperative, FakeStructuredParser.Parsing("next", 200)], new StructuredParseLimits { Timeout = budget }, _time);

		// Act
		StructuredParseOutcome outcome = Parse(chain, DEVICE_LINE);

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.True(outcome.Reason is StructuredParseReason.TimedOut or StructuredParseReason.ParserThrew, $"The reason was {outcome.Reason}.");
		AssertNoDeviceText(outcome);
	}

	/// <summary>
	/// Verifies that a parser that throws with a device line in the message leaves no trace of it in the outcome.
	/// </summary>
	[Fact]
	public void ParserThrows_NoDeviceText()
	{
		// Arrange
		FakeStructuredParser throwing = new("throwing", 100, static _ => throw new InvalidOperationException(DEVICE_LINE, new FormatException(DEVICE_LINE)));
		StructuredOutputParserChain chain = new([throwing]);

		// Act
		StructuredParseOutcome outcome = Parse(chain, DEVICE_LINE);

		// Assert
		Assert.Equal(StructuredParseReason.ParserThrew, outcome.Reason);
		AssertNoDeviceText(outcome);
	}

	/// <summary>
	/// Verifies that an output over the limit is refused with the fixed sentence and does not echo the output.
	/// </summary>
	[Fact]
	public void InputTooLarge_NoDeviceText()
	{
		// Arrange
		StructuredOutputParserChain chain = new([FakeStructuredParser.Parsing("p", 200)], new StructuredParseLimits { MaxInputLength = 5 });

		// Act
		StructuredParseOutcome outcome = Parse(chain, DEVICE_LINE);

		// Assert
		Assert.Equal(StructuredParseReason.InputTooLarge, outcome.Reason);
		AssertNoDeviceText(outcome);
	}

	/// <summary>
	/// Verifies that the outcome of every reason the chain can give is the same text whatever the call was, so no call can leak into it.
	/// </summary>
	[Fact]
	public void FailureOutcomes_AreTheSameForADifferentOutput()
	{
		// Arrange
		FakeStructuredParser throwing = new("throwing", 100, static _ => throw new InvalidOperationException("x"));
		StructuredOutputParserChain chain = new([throwing]);

		// Act
		StructuredParseOutcome secret = chain.TryParse("cisco_ios", "show secret " + DEVICE_LINE, DEVICE_LINE, DEVICE_LINE, DEVICE_LINE, cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome plain = chain.TryParse("cisco_ios", "show version", "plain", null, null, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(plain.Message, secret.Message);
		Assert.Equal(plain.Reason, secret.Reason);
	}

	private static void AssertNoDeviceText(StructuredParseOutcome outcome)
	{
		Assert.Null(outcome.Node);
		Assert.DoesNotContain("hunter2", outcome.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("FOC1234ABCD", outcome.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("core-sw-91", outcome.Message, StringComparison.Ordinal);
	}

	#endregion
}
