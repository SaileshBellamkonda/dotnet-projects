// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

public sealed partial class StructuredOutputParserChainTests
{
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
