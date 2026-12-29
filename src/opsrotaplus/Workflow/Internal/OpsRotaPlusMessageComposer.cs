// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json.Nodes;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Implements <see cref="IOpsRotaPlusMessageComposer"/> with a plain English text.
/// </summary>
/// <remarks>
/// The body starts with the subject, so it can be read on its own. The subject names the problem by the <c>alertname</c>
/// label of the data, else its <c>summary</c> annotation, those of the alert before those of its firing members, and by
/// the dedup key when the data has neither. Only e-mail, Slack, Teams and webhook messages quote the alert data, and only
/// its first characters. In Slack and Teams messages the text of the alert is escaped, so that it makes no mention and no
/// link under another name.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusMessageComposer : IOpsRotaPlusMessageComposer
{
	private const int MAX_DATA_LENGTH = 1000;
	// Short enough to leave the rest of a text message its room.
	private const int MAX_NAME_LENGTH = 120;
	private const int MAX_REFERENCE_LENGTH = 200;
	private const string CUT_MARK = "...";

	/// <inheritdoc/>
	public Task<AlertMessage> ComposeAsync(Alert alert, int level, Guid recipientUserId, NotificationType channel, AlertNotificationPurpose purpose, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(alert);
		cancellationToken.ThrowIfCancellationRequested();

		string headline = purpose switch
		{
			AlertNotificationPurpose.Page => "Alert needs acknowledgement",
			AlertNotificationPurpose.Reminder => "Alert deadline reminder",
			AlertNotificationPurpose.Fallback => "Alert that nobody acknowledged",
			AlertNotificationPurpose.Notice => "Alert deadline cannot be read",
			_ => throw new ArgumentOutOfRangeException(nameof(purpose)),
		};

		// The dedup key of an alert of a source is a hash, which tells the person who is paged nothing.
		string problem = ProblemName(alert.Data) is { } name ? Cut(name, MAX_NAME_LENGTH) : OneLine(alert.DedupKey);
		string subject = Cut($"{headline} ({alert.Severity}): {Inert(channel, problem)}", AlertMessage.MaxSubjectLength);

		StringBuilder body = new(subject);
		body.Append('\n').Append("Alert: ").Append(alert.Id);
		if (level > 0)
		{
			body.Append('\n').Append(CultureInfo.InvariantCulture, $"Level: {level}");
		}

		body.Append('\n').Append("Opened: ").Append(Time(alert.OpenedAt));
		if (alert.Deadline.ResolveBy is { } resolveBy)
		{
			body.Append('\n').Append("Resolve by: ").Append(Time(resolveBy));
		}

		if (alert.TicketReference is { } reference)
		{
			body.Append('\n').Append("Ticket: ").Append(Inert(channel, Cut(OneLine(reference), MAX_REFERENCE_LENGTH)));
		}

		// A text message is billed by its length, a call reads the body aloud and a push payload is small.
		if (channel is NotificationType.Email or NotificationType.Slack or NotificationType.MicrosoftTeams or NotificationType.Webhook)
		{
			body.Append('\n').Append("Data: ").Append(Inert(channel, Cut(alert.Data.ToJsonString(), MAX_DATA_LENGTH)));
		}

		return Task.FromResult(new AlertMessage { Subject = subject, Body = Cut(body.ToString(), AlertMessage.MaxBodyLength) });
	}

	private static string Time(DateTime time) => time.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

	// The data may come from a caller of the API, so nothing of its shape is assumed.
	private static string? ProblemName(JsonNode data)
	{
		if (data is not JsonObject root)
		{
			return null;
		}

		JsonObject[] parts =
		[
			root,
			.. (root["members"] as JsonArray ?? []).OfType<JsonObject>().Where(static member => Text(member["status"]) == "firing"),
		];

		return parts.Select(static part => Text((part["labels"] as JsonObject)?["alertname"])).FirstOrDefault(static text => text is not null)
			?? parts.Select(static part => Text((part["annotations"] as JsonObject)?["summary"])).FirstOrDefault(static text => text is not null);
	}

	private static string? Text(JsonNode? node)
		=> node is JsonValue value && value.TryGetValue(out string? text) && OneLine(text).Trim() is { Length: > 0 } line ? line : null;

	// Caller text with a line break could add headers to an e-mail subject or fake a line, a direction mark shows an address
	// backwards, and a voice call cannot speak what XML does not allow.
	private static string OneLine(string value) => string.Create(value.Length, value, static (span, source) =>
	{
		for (int index = 0; index < source.Length; index++)
		{
			char character = source[index];
			span[index] = char.IsControl(character) || character is '\u2028' or '\u2029' or (>= '\u202A' and <= '\u202E')
				or (>= '\u2066' and <= '\u2069') or '\uFFFE' or '\uFFFF'
					? ' '
					: character;
		}
	});

	// Slack reads <...> as a mention or a link, and Teams also [name](address); an alert source must make neither.
	private static string Inert(NotificationType channel, string value)
		=> channel is NotificationType.Slack or NotificationType.MicrosoftTeams
			? value.Replace("&", "&amp;", StringComparison.Ordinal)
				.Replace("<", "&lt;", StringComparison.Ordinal)
				.Replace(">", "&gt;", StringComparison.Ordinal)
				.Replace("](", "] (", StringComparison.Ordinal)
			: value;

	private static string Cut(string value, int length)
	{
		if (value.Length <= length)
		{
			return value;
		}

		int end = length - CUT_MARK.Length;
		if (char.IsHighSurrogate(value[end - 1]))
		{
			end--;
		}

		return string.Concat(value.AsSpan(0, end), CUT_MARK);
	}
}
