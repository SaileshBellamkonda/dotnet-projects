// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.OpsRotaPlus.Api.Calendar;

// The part of RFC 5545 a feed needs: events with UTC times and a summary, no time zones and no recurrence.
internal static class CalendarWriter
{
	public const string CONTENT_TYPE = "text/calendar; charset=utf-8";

	// Octets of a line without its line end.
	private const int MAX_LINE_OCTETS = 75;

	private const string UTC_FORMAT = "yyyyMMdd'T'HHmmss'Z'";

	public static string Write(IEnumerable<CalendarEvent> events, TimeProvider clock)
	{
		StringBuilder calendar = new();
		string stamp = Utc(clock.GetUtcNow().UtcDateTime);

		Line(calendar, "BEGIN:VCALENDAR");
		Line(calendar, "VERSION:2.0");
		Line(calendar, "PRODID:-//GoldBull//OpsRotaPlus//EN");

		foreach (CalendarEvent item in events)
		{
			string start = Utc(item.Start);

			Line(calendar, "BEGIN:VEVENT");
			Line(calendar, $"UID:{item.SourceId:N}-{start}@opsrotaplus");
			Line(calendar, $"DTSTAMP:{stamp}");
			Line(calendar, $"DTSTART:{start}");
			Line(calendar, $"DTEND:{Utc(item.End)}");
			Line(calendar, $"SUMMARY:{Text(item.Summary)}");
			Line(calendar, "END:VEVENT");
		}

		Line(calendar, "END:VCALENDAR");

		return calendar.ToString();
	}

	private static string Utc(DateTime time) => time.ToString(UTC_FORMAT, CultureInfo.InvariantCulture);

	// TEXT escaping. A control character other than the tab is not allowed in a value and is left out.
	private static string Text(string value)
	{
		StringBuilder text = new(value.Length);

		foreach (char character in value.ReplaceLineEndings("\n"))
		{
			switch (character)
			{
				case '\n':
					text.Append("\\n");
					break;
				case '\\' or ',' or ';':
					text.Append('\\').Append(character);
					break;
				default:
					if (character == '\t' || !char.IsControl(character))
					{
						text.Append(character);
					}

					break;
			}
		}

		return text.ToString();
	}

	// Folds by octets of UTF-8 and only between characters.
	private static void Line(StringBuilder calendar, string line)
	{
		int octets = 0;
		Span<char> characters = stackalloc char[2];

		foreach (Rune rune in line.EnumerateRunes())
		{
			if (octets + rune.Utf8SequenceLength > MAX_LINE_OCTETS)
			{
				calendar.Append("\r\n ");
				octets = 1;
			}

			calendar.Append(characters[..rune.EncodeToUtf16(characters)]);
			octets += rune.Utf8SequenceLength;
		}

		calendar.Append("\r\n");
	}
}
