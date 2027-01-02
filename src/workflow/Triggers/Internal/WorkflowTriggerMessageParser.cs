// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Unicode;

namespace GoldBull.Workflow.Triggers.Internal;

/// <summary>Turns a raw message into what the action of a subscription works with, or says why it goes no further.</summary>
/// <remarks>A message is untrusted input. Nothing of it goes into an exception or a result but a reason code.</remarks>
/// <param name="engine">The engine that parses the expressions of a subscription, with its limits.</param>
internal sealed class WorkflowTriggerMessageParser(IJmesPathEngine engine)
{
	// As for a webhook body: the event adds a level around it, and the serializer and the expressions stop at 64.
	private const int MAX_BODY_DEPTH = 60;

	/// <summary>Checks and reads a message.</summary>
	/// <param name="subscription">The name of the subscription.</param>
	/// <param name="options">The validated options of the subscription.</param>
	/// <param name="message">The message as received.</param>
	/// <param name="parsed">The message, when it goes on to the action.</param>
	/// <param name="result">The outcome, when the message goes no further.</param>
	/// <returns><see langword="true"/> when the message goes on to the action.</returns>
	public bool TryParse(
		string subscription,
		WorkflowTriggerOptions options,
		WorkflowTriggerMessage message,
		[NotNullWhen(true)] out WorkflowTriggerParsedMessage? parsed,
		[NotNullWhen(false)] out WorkflowTriggerResult? result)
	{
		parsed = null;
		if (message.Body.Length > options.MaxBodyBytes)
		{
			result = Rejected(WorkflowTriggerReasons.TOO_LARGE);
			return false;
		}

		if (!TryParseBody(message.Body.Span, out JsonNode? body))
		{
			result = Rejected(WorkflowTriggerReasons.INVALID_BODY);
			return false;
		}

		WorkflowMessageEvent messageEvent = new(
			subscription,
			message.MessageId ?? string.Empty,
			message.Subject,
			message.ContentType,
			body,
			CopyHeaders(message.Headers, options.HeaderAllowList),
			message.SentAt);
		string eventText = JsonPayloadSerializer.Default.Serialize(messageEvent)!;
		JsonNode document = JsonNode.Parse(eventText)!;

		try
		{
			if (options.Filter is { } filter && !(engine.Parse(filter).TryEvaluateBoolean(document, out bool matched) && matched))
			{
				result = new WorkflowTriggerResult(WorkflowTriggerOutcome.Filtered);
				return false;
			}

			// A configured expression decides alone: when it gives no key, the message id does not stand in for it.
			string? key = options.MessageKeyExpression is { } expression ? ReadText(engine.Parse(expression).Evaluate(document)) : message.MessageId;
			if (string.IsNullOrWhiteSpace(key))
			{
				result = Rejected(WorkflowTriggerReasons.NO_KEY);
				return false;
			}

			string? input = options.Input is { } projection ? engine.Parse(projection).Evaluate(document)?.ToJsonString() : eventText;
			parsed = new WorkflowTriggerParsedMessage(messageEvent, document, key, input);
			result = null;
			return true;
		}
		catch (JmesPathException)
		{
			result = Rejected(WorkflowTriggerReasons.EXPRESSION_FAILED);
			return false;
		}
	}

	private static WorkflowTriggerResult Rejected(string reason) => new(WorkflowTriggerOutcome.Rejected, reason);

	private static bool TryParseBody(ReadOnlySpan<byte> body, out JsonNode? json)
	{
		json = null;
		if (body.IsEmpty)
		{
			return true;
		}

		// The parser checks neither: both would surface later, as an error no reason code covers.
		if (!Utf8.IsValid(body))
		{
			return false;
		}

		try
		{
			// A repeated name would leave the workflow and the expressions to pick different values.
			json = JsonNode.Parse(body, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = MAX_BODY_DEPTH });

			// Writing the node reads every string, which refuses an escaped half of a surrogate pair.
			_ = json?.ToJsonString();
			return true;
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			json = null;
			return false;
		}
	}

	// The configured spelling is the name in the event, so that an expression can rely on it.
	private static Dictionary<string, string> CopyHeaders(IReadOnlyDictionary<string, string> headers, IList<string> allowed)
	{
		Dictionary<string, string> copied = new(StringComparer.Ordinal);
		foreach (string name in allowed)
		{
			if (headers.TryGetValue(name, out string? value))
			{
				copied[name] = value;
			}
		}

		return copied;
	}

	/// <summary>Reads the value of an expression that names a message or an instance.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The text of a string or a number; <see langword="null"/> for anything else.</returns>
	internal static string? ReadText(JsonNode? value)
		=> value is JsonValue scalar && scalar.GetValueKind() is JsonValueKind.String or JsonValueKind.Number ? scalar.ToString() : null;
}
