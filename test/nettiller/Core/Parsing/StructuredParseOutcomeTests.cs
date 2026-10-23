// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="StructuredParseOutcome"/>: the document, the reason, and the fixed message of a reason.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredParseOutcomeTests
{
	[Fact]
	public void Parsed_WithADocument_HoldsItWithoutAReasonOrAMessage()
	{
		// Arrange
		JsonNode node = new JsonObject { ["a"] = "1" };

		// Act
		StructuredParseOutcome outcome = StructuredParseOutcome.Parsed(node);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, outcome.Status);
		Assert.Same(node, outcome.Node);
		Assert.Equal(StructuredParseReason.None, outcome.Reason);
		Assert.Null(outcome.Message);
	}

	[Fact]
	public void Parsed_WithoutADocument_Throws()
	{
		// Arrange & Act
		ArgumentNullException ex = Assert.Throws<ArgumentNullException>(() => StructuredParseOutcome.Parsed(null!));

		// Assert
		Assert.Equal("node", ex.ParamName);
	}

	[Fact]
	public void NotFound_HasNoDocumentAndTheNoMatchReason()
	{
		// Arrange & Act
		StructuredParseOutcome outcome = StructuredParseOutcome.NotFound();

		// Assert
		Assert.Equal(StructuredParseStatus.NotFound, outcome.Status);
		Assert.Null(outcome.Node);
		Assert.Equal(StructuredParseReason.NoMatch, outcome.Reason);
	}

	[Fact]
	public void Failed_HasNoDocumentAndTheParserFailedReason()
	{
		// Arrange & Act
		StructuredParseOutcome outcome = StructuredParseOutcome.Failed();

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Null(outcome.Node);
		Assert.Equal(StructuredParseReason.ParserFailed, outcome.Reason);
	}

	[Theory]
	[InlineData(StructuredParseReason.NoParser, "No structured output parser is registered.")]
	[InlineData(StructuredParseReason.NoMatch, "No structured output parser covers the platform and command.")]
	[InlineData(StructuredParseReason.ParserThrew, "A structured output parser failed with an error.")]
	[InlineData(StructuredParseReason.InputTooLarge, "The output is larger than the structured output parsers accept.")]
	[InlineData(StructuredParseReason.TimedOut, "The structured output parsers used more time than allowed.")]
	public void Message_ForAReason_IsTheFixedSentenceOfThatReason(StructuredParseReason reason, string expected)
	{
		// Arrange
		StructuredParseOutcome outcome = StructuredParseOutcome.Without(StructuredParseStatus.Failed, reason);

		// Act
		string? message = outcome.Message;

		// Assert
		Assert.Equal(expected, message);
	}

	[Fact]
	public void Message_ForTheParserFailedReason_IsPresentWhileTheOutcomeIsFailed()
	{
		// Arrange
		StructuredParseOutcome outcome = StructuredParseOutcome.Failed();

		// Act
		string? message = outcome.Message;

		// Assert
		Assert.Equal(StructuredParseStatus.Failed, outcome.Status);
		Assert.Equal(StructuredParseReason.ParserFailed, outcome.Reason);
		Assert.False(string.IsNullOrWhiteSpace(message));
	}

	[Fact]
	public void Message_EveryReasonOfTheEnum_HasASentenceExceptNone()
	{
		// Arrange
		StructuredParseReason[] reasons = [.. Enum.GetValues<StructuredParseReason>().Where(static reason => reason != StructuredParseReason.None)];

		// Act
		string?[] messages = [.. reasons.Select(static reason => StructuredParseOutcome.Without(StructuredParseStatus.Failed, reason).Message)];

		// Assert
		Assert.All(messages, static message => Assert.False(string.IsNullOrWhiteSpace(message)));
		Assert.Equal(messages.Length, messages.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(6, messages.Length);
	}

	[Fact]
	public void Message_ForAnUndefinedReason_IsAGenericSentence()
	{
		// Arrange
		StructuredParseOutcome outcome = StructuredParseOutcome.Without(StructuredParseStatus.Failed, (StructuredParseReason)99);

		// Act
		string? message = outcome.Message;

		// Assert
		Assert.Equal("The output could not be parsed.", message);
	}
}
