// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>
/// What a raw message becomes: the event, the key and the input. The expectations come from the trigger contract: an empty
/// body is a null body, expressions see camel case member names, only the allowed headers pass, and the key is the value
/// of the key expression when one is set, else the message id. The body depth of 60 is that of a webhook body.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParsingMessageTests
{
	[Fact]
	public void Parse_Message_BecomesTheEvent()
	{
		Dictionary<string, string> headers = new() { ["x-tenant"] = "acme", ["authorization"] = "secret" };

		WorkflowMessageEvent messageEvent = Parsed(
			TriggerTestHost.Message(headers: headers),
			static options =>
			{
				options.HeaderAllowList.Add("x-tenant");
				options.HeaderAllowList.Add("x-absent");
			}).Event;

		Assert.Equal("orders", messageEvent.Source);
		Assert.Equal("m-1", messageEvent.MessageId);
		Assert.Equal("created", messageEvent.Subject);
		Assert.Equal("application/json", messageEvent.ContentType);
		Assert.Equal("""{"orderId":"order-1"}""", messageEvent.Body!.ToJsonString());
		Assert.Equal(new KeyValuePair<string, string>("x-tenant", "acme"), Assert.Single(messageEvent.Headers));
		Assert.Equal(DateTimeOffset.UnixEpoch, messageEvent.SentAt);
	}

	[Theory]
	[InlineData("")]
	[InlineData("null")]
	public void Parse_EmptyOrNullBody_HasANullBody(string body)
		=> Assert.Null(Parsed(TriggerTestHost.Message(body)).Event.Body);

	[Fact]
	public void Parse_MessageWithoutId_HasAnEmptyId()
	{
		WorkflowTriggerParsedMessage parsed = Parsed(TriggerTestHost.Message(messageId: null), static options => options.MessageKeyExpression = "body.orderId");

		Assert.Equal(string.Empty, parsed.Event.MessageId);
		Assert.Equal("order-1", parsed.Key);
	}

	[Fact]
	public void Parse_WithoutKeyExpression_UsesTheMessageId()
		=> Assert.Equal("m-1", Parsed(TriggerTestHost.Message()).Key);

	/// <summary>Verifies that a number is as good a business key as a string.</summary>
	[Fact]
	public void Parse_KeyExpressionThatGivesANumber_UsesItsText()
		=> Assert.Equal("42", Parsed(TriggerTestHost.Message("""{"orderId":42}"""), static options => options.MessageKeyExpression = "body.orderId").Key);

	/// <summary>Verifies the camel case names the expressions see, and that the whole event is the input by default.</summary>
	[Fact]
	public void Parse_WithoutProjection_TakesTheEventAsInput()
	{
		string input = Parsed(TriggerTestHost.Message(headers: new() { ["x-tenant"] = "acme" }), static options => options.HeaderAllowList.Add("x-tenant")).Input!;

		Assert.Equal(
			"""{"source":"orders","messageId":"m-1","subject":"created","contentType":"application/json","body":{"orderId":"order-1"},"headers":{"x-tenant":"acme"},"sentAt":"1970-01-01T00:00:00+00:00"}""",
			input);
	}

	[Fact]
	public void Parse_Projection_GivesTheInput()
	{
		string? input = Parsed(TriggerTestHost.Message(), static options => options.Input = "{id: body.orderId, from: source, key: messageId}").Input;

		Assert.Equal("""{"id":"order-1","from":"orders","key":"m-1"}""", input);
	}

	[Fact]
	public void Parse_ProjectionThatGivesNothing_HasNoInput()
		=> Assert.Null(Parsed(TriggerTestHost.Message(), static options => options.Input = "body.missing").Input);

	/// <summary><c>abs</c> of a string is an invalid-type error in JMESPath.</summary>
	[Fact]
	public void Parse_ProjectionThatFails_IsRejected()
		=> Assert.Equal(
			Rejected(WorkflowTriggerReasons.EXPRESSION_FAILED),
			Settled(TriggerTestHost.Message(), static options => options.Input = "abs(body.orderId)"));

	/// <summary>Only <c>true</c> lets a message through, as for a webhook filter.</summary>
	[Theory]
	[InlineData("body.orderId")]
	[InlineData("body.missing")]
	public void Parse_FilterThatGivesNoBoolean_IsFiltered(string filter)
		=> Assert.Equal(new WorkflowTriggerResult(WorkflowTriggerOutcome.Filtered), Settled(TriggerTestHost.Message(), options => options.Filter = filter));

	/// <summary>A repeated name would leave a workflow and the expressions to pick different values.</summary>
	[Fact]
	public void Parse_BodyWithARepeatedName_IsRejected()
		=> Assert.Equal(Rejected(WorkflowTriggerReasons.INVALID_BODY), Settled(TriggerTestHost.Message("""{"a":1,"a":2}""")));

	/// <summary>Verifies that text which is not UTF-8, or a half surrogate pair, is refused here and not by a later step.</summary>
	/// <param name="bytes">The body, as hexadecimal.</param>
	[Theory]
	[InlineData("22FF22")]
	[InlineData("225C756438303022")]
	[InlineData("7B225C7564383030223A317D")]
	public void Parse_BodyThatIsNotText_IsRejected(string bytes)
		=> Assert.Equal(Rejected(WorkflowTriggerReasons.INVALID_BODY), Settled(TriggerTestHost.Message() with { Body = Convert.FromHexString(bytes) }));

	[Fact]
	public void Parse_BodyAtTheDepthLimit_IsAccepted()
		=> Assert.NotNull(Parsed(TriggerTestHost.Message(new string('[', 60) + new string(']', 60))).Event.Body);

	[Fact]
	public void Parse_BodyBeyondTheDepthLimit_IsRejected()
		=> Assert.Equal(Rejected(WorkflowTriggerReasons.INVALID_BODY), Settled(TriggerTestHost.Message(new string('[', 61) + new string(']', 61))));

	[Fact]
	public void Parse_BodyAtTheSizeLimit_IsAccepted()
	{
		WorkflowTriggerMessage message = TriggerTestHost.Message();

		Assert.Equal("m-1", Parsed(message, options => options.MaxBodyBytes = message.Body.Length).Key);
	}

	/// <summary>Verifies that the size is checked before the body is read, so an oversized body is never parsed.</summary>
	[Fact]
	public void Parse_OversizedBodyThatIsNotJson_IsTooLarge()
		=> Assert.Equal(Rejected(WorkflowTriggerReasons.TOO_LARGE), Settled(TriggerTestHost.Message("not json"), static options => options.MaxBodyBytes = 4));

	private static WorkflowTriggerResult Rejected(string reason) => new(WorkflowTriggerOutcome.Rejected, reason);

	private static WorkflowTriggerParsedMessage Parsed(WorkflowTriggerMessage message, Action<WorkflowTriggerOptions>? configure = null)
	{
		(WorkflowTriggerParsedMessage? parsed, WorkflowTriggerResult? result) = Parse(message, configure);
		Assert.Null(result);
		Assert.NotNull(parsed);
		return parsed;
	}

	private static WorkflowTriggerResult Settled(WorkflowTriggerMessage message, Action<WorkflowTriggerOptions>? configure = null)
	{
		(WorkflowTriggerParsedMessage? parsed, WorkflowTriggerResult? result) = Parse(message, configure);
		Assert.Null(parsed);
		Assert.NotNull(result);
		return result;
	}

	private static (WorkflowTriggerParsedMessage? Parsed, WorkflowTriggerResult? Result) Parse(WorkflowTriggerMessage message, Action<WorkflowTriggerOptions>? configure)
	{
		WorkflowTriggerOptions options = new() { WorkflowName = "Orders" };
		configure?.Invoke(options);

		_ = new WorkflowTriggerMessageParser(new JmesPathEngine())
			.TryParse(TriggerTestHost.SUBSCRIPTION, options, message, out WorkflowTriggerParsedMessage? parsed, out WorkflowTriggerResult? result);
		return (parsed, result);
	}
}
