// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Tests <see cref="WorkflowChatCardValue"/>. A card value comes back from a chat service, so anything but exactly what
/// was written is refused. The longest text is the 2000 characters that Slack allows for the value of a button.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowChatCardValueTests
{
	private const string APPROVE = """{"v":1,"hub":"main","id":"a1","d":"approve"}""";

	/// <summary>Verifies the written form, which cards that are already posted keep sending.</summary>
	/// <param name="decision">The decision.</param>
	/// <param name="expected">The written decision.</param>
	[Theory]
	[InlineData(ApprovalDecision.Approve, "approve")]
	[InlineData(ApprovalDecision.Deny, "deny")]
	public void Serialize_Decision_WritesTheStableForm(ApprovalDecision decision, string expected)
		=> Assert.Equal(
			$$"""{"v":1,"hub":"main","id":"a1","d":"{{expected}}"}""",
			new WorkflowChatCardValue(WorkflowChatCardValue.CURRENT_VERSION, "main", "a1", decision).Serialize());

	/// <summary>Verifies that a written value is read back, whatever characters the names hold.</summary>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="approvalId">The approval id.</param>
	[Theory]
	[InlineData("main", "0f8fad5bd9cb469fa16570867728950e")]
	[InlineData("hub \"<&>\"", "a\\b}{,:")]
	[InlineData("\u00fc\u4e2d", "\ud83d\ude00")]
	public void TryParse_WrittenValue_GivesTheSameValue(string taskHub, string approvalId)
	{
		WorkflowChatCardValue written = new(1, taskHub, approvalId, ApprovalDecision.Deny);

		Assert.True(WorkflowChatCardValue.TryParse(written.Serialize(), out WorkflowChatCardValue? read));
		Assert.Equal(written, read);
	}

	/// <summary>Verifies that the longest names still give a value that fits.</summary>
	[Fact]
	public void Serialize_LongestNames_FitsTheMaximumLength()
	{
		string name = new('\u4e2d', WorkflowChatCardValue.MAXIMUM_NAME_LENGTH);

		string text = new WorkflowChatCardValue(1, name, name, ApprovalDecision.Approve).Serialize();

		Assert.True(text.Length <= WorkflowChatCardValue.MAXIMUM_LENGTH);
		Assert.True(WorkflowChatCardValue.TryParse(text, out _));
	}

	/// <summary>Verifies that the value the other cases change is itself accepted.</summary>
	[Fact]
	public void TryParse_ValidText_Succeeds()
		=> Assert.True(WorkflowChatCardValue.TryParse(APPROVE, out _));

	/// <summary>Verifies that anything that is not exactly a card value is refused, without an exception.</summary>
	/// <param name="text">The hostile text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("approve")]
	[InlineData("null")]
	[InlineData("1")]
	[InlineData("\"text\"")]
	[InlineData("[]")]
	[InlineData("{}")]
	[InlineData("""{"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"approve","x":1}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"deny","d":"approve"}""")]
	[InlineData("""{"v":1,"v":1,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"V":1,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":2,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":"1","hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1.0,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":99999999999999999999,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":null,"id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":{"a":1},"id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":7,"d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a\n1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a\u0000","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"\ud800","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"\udc00","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"\ud800"}""")]
	[InlineData("""{"\ud800":1,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"timeout"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"Approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":1}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"approve",}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"approve"}{}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"approve"} x""")]
	[InlineData("""/**/{"v":1,"hub":"main","id":"a1","d":"approve"}""")]
	[InlineData("""{"v":1,"hub":"main","id":"a1","d":"approve" """)]
	public void TryParse_HostileText_Refuses(string? text)
	{
		Assert.False(WorkflowChatCardValue.TryParse(text, out WorkflowChatCardValue? value));
		Assert.Null(value);
	}

	/// <summary>
	/// Verifies that half a surrogate pair that is not escaped is refused. It is built here because the metadata of an
	/// attribute stores UTF-8, which cannot hold it.
	/// </summary>
	[Fact]
	public void UnpairedSurrogate_IsRefused()
	{
		string id = string.Concat("a", "\ud800".AsSpan());

		Assert.False(WorkflowChatCardValue.TryParse(APPROVE.Replace("a1", id, StringComparison.Ordinal), out _));
		Assert.Throws<ArgumentException>(() => new WorkflowChatCardValue(1, "main", id, ApprovalDecision.Approve));
	}

	/// <summary>Verifies that a text past the maximum length is refused, also when it is otherwise valid.</summary>
	[Fact]
	public void TryParse_TextPastTheMaximumLength_Refuses()
		=> Assert.False(WorkflowChatCardValue.TryParse(APPROVE + new string(' ', WorkflowChatCardValue.MAXIMUM_LENGTH), out _));

	/// <summary>Verifies that deep nesting within the maximum length is refused.</summary>
	[Fact]
	public void TryParse_DeepNesting_Refuses()
		=> Assert.False(WorkflowChatCardValue.TryParse(new string('[', WorkflowChatCardValue.MAXIMUM_LENGTH), out _));

	/// <summary>Verifies that a name past the maximum length is refused.</summary>
	[Fact]
	public void TryParse_NamePastTheMaximumLength_Refuses()
	{
		string id = new('a', WorkflowChatCardValue.MAXIMUM_NAME_LENGTH + 1);

		Assert.False(WorkflowChatCardValue.TryParse($$"""{"v":1,"hub":"main","id":"{{id}}","d":"approve"}""", out _));
	}

	/// <summary>Verifies that a value that could not be read back cannot be made.</summary>
	/// <param name="version">The version.</param>
	/// <param name="taskHub">The task hub.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="decision">The decision.</param>
	[Theory]
	[InlineData(0, "main", "a1", ApprovalDecision.Approve)]
	[InlineData(2, "main", "a1", ApprovalDecision.Approve)]
	[InlineData(1, null, "a1", ApprovalDecision.Approve)]
	[InlineData(1, "", "a1", ApprovalDecision.Approve)]
	[InlineData(1, "main", null, ApprovalDecision.Approve)]
	[InlineData(1, "main", "", ApprovalDecision.Approve)]
	[InlineData(1, "main", "a\r1", ApprovalDecision.Approve)]
	[InlineData(1, "main", "a1", ApprovalDecision.TimeOut)]
	[InlineData(1, "main", "a1", (ApprovalDecision)42)]
	public void Constructor_InvalidPart_Throws(int version, string? taskHub, string? approvalId, ApprovalDecision decision)
		=> Assert.ThrowsAny<ArgumentException>(() => new WorkflowChatCardValue(version, taskHub!, approvalId!, decision));

	/// <summary>Verifies that a name past the maximum length cannot be used.</summary>
	[Fact]
	public void Constructor_NamePastTheMaximumLength_Throws()
	{
		string name = new('a', WorkflowChatCardValue.MAXIMUM_NAME_LENGTH + 1);

		Assert.Throws<ArgumentException>(() => new WorkflowChatCardValue(1, name, "a1", ApprovalDecision.Approve));
		Assert.Throws<ArgumentException>(() => new WorkflowChatCardValue(1, "main", name, ApprovalDecision.Approve));
	}

	/// <summary>Verifies the key that steps and workflows share for the wait a service asked for.</summary>
	[Fact]
	public void RetryAfterSeconds_IsTheSharedKey()
		=> Assert.Equal("retryAfterSeconds", WorkflowFailureProperties.RETRY_AFTER_SECONDS);
}
