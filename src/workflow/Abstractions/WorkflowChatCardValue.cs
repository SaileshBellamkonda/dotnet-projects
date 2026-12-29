// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow;

/// <summary>The value a button of a chat approval card sends back: which approval it is and what the button decides.</summary>
/// <remarks>
/// <para>
/// A value comes back from a chat service and is data a client can change. <see cref="TryParse"/> accepts only the exact
/// members that <see cref="Serialize"/> writes, but it proves neither who sends the value nor that they may decide: the
/// receiver verifies the request first and checks the task hub, the approval and the rights afterwards.
/// </para>
/// <para>
/// The text is a JSON object with the members <c>v</c>, <c>hub</c>, <c>id</c> and <c>d</c>, where <c>d</c> is
/// <c>approve</c> or <c>deny</c>. Cards that are already posted keep sending it, so a change to the form needs a new
/// version.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed record WorkflowChatCardValue
{
	/// <summary>The only version that is written and read.</summary>
	public const int CURRENT_VERSION = 1;

	/// <summary>The longest text <see cref="TryParse"/> reads, which is also the longest value of a Slack button.</summary>
	public const int MAXIMUM_LENGTH = 2000;

	/// <summary>The longest task hub name and approval id, in UTF-16 characters.</summary>
	public const int MAXIMUM_NAME_LENGTH = 128;

	private const string VERSION_MEMBER = "v";
	private const string TASK_HUB_MEMBER = "hub";
	private const string APPROVAL_ID_MEMBER = "id";
	private const string DECISION_MEMBER = "d";
	private const string APPROVE = "approve";
	private const string DENY = "deny";

	/// <summary>Initializes a new instance of the <see cref="WorkflowChatCardValue"/> class.</summary>
	/// <param name="version">The version of the value, which is <see cref="CURRENT_VERSION"/>.</param>
	/// <param name="taskHub">The task hub of the approval.</param>
	/// <param name="approvalId">The approval id.</param>
	/// <param name="decision">The decision of the button, <see cref="ApprovalDecision.Approve"/> or <see cref="ApprovalDecision.Deny"/>.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="taskHub"/> or <paramref name="approvalId"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when <paramref name="taskHub"/> or <paramref name="approvalId"/> is empty, longer than
	/// <see cref="MAXIMUM_NAME_LENGTH"/>, holds a control character or is not well-formed UTF-16.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="version"/> or <paramref name="decision"/> is another value.</exception>
	public WorkflowChatCardValue(int version, string taskHub, string approvalId, ApprovalDecision decision)
	{
		ArgumentOutOfRangeException.ThrowIfNotEqual(version, CURRENT_VERSION);
		ArgumentNullException.ThrowIfNull(taskHub);
		ArgumentNullException.ThrowIfNull(approvalId);
		if (!IsName(taskHub))
		{
			throw new ArgumentException("The task hub name is empty, too long or holds a character that is not allowed.", nameof(taskHub));
		}

		if (!IsName(approvalId))
		{
			throw new ArgumentException("The approval id is empty, too long or holds a character that is not allowed.", nameof(approvalId));
		}

		if (decision is not (ApprovalDecision.Approve or ApprovalDecision.Deny))
		{
			throw new ArgumentOutOfRangeException(nameof(decision), decision, "A button approves or denies.");
		}

		Version = version;
		TaskHub = taskHub;
		ApprovalId = approvalId;
		Decision = decision;
	}

	/// <summary>Gets the version of the value.</summary>
	public int Version { get; }

	/// <summary>Gets the task hub of the approval.</summary>
	public string TaskHub { get; }

	/// <summary>Gets the approval id.</summary>
	public string ApprovalId { get; }

	/// <summary>Gets the decision of the button.</summary>
	public ApprovalDecision Decision { get; }

	/// <summary>Reads a value from the text a chat service sent back.</summary>
	/// <param name="text">The text, which is not trusted.</param>
	/// <param name="value">The value, or <see langword="null"/> when the text was refused.</param>
	/// <returns>
	/// <see langword="true"/> when the text is one JSON object with each member once, no other member and every part
	/// allowed; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool TryParse([NotNullWhen(true)] string? text, [NotNullWhen(true)] out WorkflowChatCardValue? value)
	{
		value = null;
		if (text is null || text.Length > MAXIMUM_LENGTH)
		{
			return false;
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(text);
			return TryRead(document.RootElement, out value);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
		{
			// Not JSON, or a string with half a surrogate pair, written out or escaped.
			return false;
		}
	}

	/// <summary>Writes the value as the text a button carries.</summary>
	/// <returns>The text, never longer than <see cref="MAXIMUM_LENGTH"/>.</returns>
	public string Serialize()
	{
		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			writer.WriteStartObject();
			writer.WriteNumber(VERSION_MEMBER, Version);
			writer.WriteString(TASK_HUB_MEMBER, TaskHub);
			writer.WriteString(APPROVAL_ID_MEMBER, ApprovalId);
			writer.WriteString(DECISION_MEMBER, Decision == ApprovalDecision.Approve ? APPROVE : DENY);
			writer.WriteEndObject();
		}

		return Encoding.UTF8.GetString(buffer.WrittenSpan);
	}

	private static bool TryRead(JsonElement root, out WorkflowChatCardValue? value)
	{
		value = null;
		if (root.ValueKind != JsonValueKind.Object)
		{
			return false;
		}

		int? version = null;
		string? taskHub = null;
		string? approvalId = null;
		ApprovalDecision? decision = null;
		foreach (JsonProperty member in root.EnumerateObject())
		{
			JsonElement element = member.Value;
			if (version is null && member.NameEquals(VERSION_MEMBER)
				&& element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out int number) && number == CURRENT_VERSION)
			{
				version = number;
			}
			else if (taskHub is null && member.NameEquals(TASK_HUB_MEMBER) && TryReadName(element, out string? hub))
			{
				taskHub = hub;
			}
			else if (approvalId is null && member.NameEquals(APPROVAL_ID_MEMBER) && TryReadName(element, out string? id))
			{
				approvalId = id;
			}
			else if (decision is null && member.NameEquals(DECISION_MEMBER) && element.ValueKind == JsonValueKind.String
				&& element.GetString() is APPROVE or DENY)
			{
				decision = element.ValueEquals(APPROVE) ? ApprovalDecision.Approve : ApprovalDecision.Deny;
			}
			else
			{
				return false;
			}
		}

		if (version is null || taskHub is null || approvalId is null || decision is null)
		{
			return false;
		}

		value = new WorkflowChatCardValue(version.Value, taskHub, approvalId, decision.Value);
		return true;
	}

	private static bool TryReadName(JsonElement element, [NotNullWhen(true)] out string? name)
	{
		name = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
		return name is not null && IsName(name);
	}

	private static bool IsName(string name)
	{
		if (name.Length is 0 or > MAXIMUM_NAME_LENGTH)
		{
			return false;
		}

		for (ReadOnlySpan<char> rest = name; !rest.IsEmpty;)
		{
			if (Rune.DecodeFromUtf16(rest, out Rune rune, out int consumed) != OperationStatus.Done || Rune.IsControl(rune))
			{
				return false;
			}

			rest = rest[consumed..];
		}

		return true;
	}
}
