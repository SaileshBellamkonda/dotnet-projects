// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Implements <see cref="IOpsRotaPlusMessageComposer"/> with a plain English text.
/// </summary>
/// <remarks>
/// The body starts with the subject, so it can be read on its own. Only e-mail, Slack, Teams and webhook messages quote
/// the alert data, and only its first characters.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusMessageComposer : IOpsRotaPlusMessageComposer
{
	private const int MAX_DATA_LENGTH = 1000;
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

		string subject = Cut($"{headline} ({alert.Severity}): {OneLine(alert.DedupKey)}", AlertMessage.MaxSubjectLength);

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
			body.Append('\n').Append("Ticket: ").Append(Cut(OneLine(reference), MAX_REFERENCE_LENGTH));
		}

		// A text message is billed by its length, a call reads the body aloud and a push payload is small.
		if (channel is NotificationType.Email or NotificationType.Slack or NotificationType.MicrosoftTeams or NotificationType.Webhook)
		{
			body.Append('\n').Append("Data: ").Append(Cut(alert.Data.ToJsonString(), MAX_DATA_LENGTH));
		}

		return Task.FromResult(new AlertMessage { Subject = subject, Body = Cut(body.ToString(), AlertMessage.MaxBodyLength) });
	}

	private static string Time(DateTime time) => time.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

	// Caller text with a line break could add headers to an e-mail subject.
	private static string OneLine(string value) => string.Create(value.Length, value, static (span, source) =>
	{
		for (int index = 0; index < source.Length; index++)
		{
			span[index] = char.IsControl(source[index]) ? ' ' : source[index];
		}
	});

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
