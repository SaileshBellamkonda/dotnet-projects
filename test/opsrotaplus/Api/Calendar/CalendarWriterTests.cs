// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.OpsRotaPlus.Api.Calendar;

/// <summary>
/// The expectations come from RFC 5545: CRLF line ends and folding at 75 octets (section 3.1), the escaping of TEXT
/// (section 3.3.11), UTC date-times (section 3.3.5) and the required properties of a calendar and an event
/// (sections 3.6 and 3.6.1).
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CalendarWriterTests
{
	private static readonly Guid _source = Guid.Parse("11111111-2222-3333-4444-555555555555");

	private static readonly DateTime _start = new(2026, 3, 1, 8, 0, 0, DateTimeKind.Utc);

	[Fact]
	public void Write_OneEvent_HasEveryRequiredPropertyInUtc()
	{
		string calendar = Write(new CalendarEvent(_source, _start, _start.AddHours(8), "Network: Ada"));

		Assert.Equal(
			[
				"BEGIN:VCALENDAR",
				"VERSION:2.0",
				"PRODID:-//GoldBull//OpsRotaPlus//EN",
				"BEGIN:VEVENT",
				"UID:11111111222233334444555555555555-20260301T080000Z@opsrotaplus",
				"DTSTAMP:20260228T120000Z",
				"DTSTART:20260301T080000Z",
				"DTEND:20260301T160000Z",
				"SUMMARY:Network: Ada",
				"END:VEVENT",
				"END:VCALENDAR",
				string.Empty,
			],
			calendar.Split("\r\n"));
	}

	[Fact]
	public void Write_NoEvent_IsAnEmptyCalendar()
		=> Assert.Equal("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//GoldBull//OpsRotaPlus//EN\r\nEND:VCALENDAR\r\n", Write());

	[Theory]
	[InlineData("a,b", "a\\,b")]
	[InlineData("a;b", "a\\;b")]
	[InlineData("a\\b", "a\\\\b")]
	[InlineData("a\nb", "a\\nb")]
	[InlineData("a\r\nb", "a\\nb")]
	[InlineData("a\rb", "a\\nb")]
	[InlineData("a\u0000\u0007b\tc", "ab\tc")]
	public void Write_ASummary_EscapesText(string summary, string expected)
		=> Assert.Contains($"\r\nSUMMARY:{expected}\r\n", Write(Event(summary)), StringComparison.Ordinal);

	[Theory]
	[InlineData('a', 200)]
	[InlineData('\u00e9', 120)]
	[InlineData('\u20ac', 90)]
	public void Write_ALongLine_FoldsAt75OctetsWithoutSplittingACharacter(char character, int count)
	{
		string summary = new(character, count);

		string calendar = Write(Event(summary));

		string[] lines = calendar.Split("\r\n");
		Assert.All(lines, static line => Assert.InRange(Encoding.UTF8.GetByteCount(line), 0, 75));
		Assert.Contains(lines, static line => line.StartsWith(' '));
		Assert.DoesNotContain('\uFFFD', calendar);
		Assert.Contains($"\r\nSUMMARY:{summary}\r\n", calendar.Replace("\r\n ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
	}

	[Fact]
	public void Write_ACharacterOfFourOctetsAtTheFold_StaysWhole()
	{
		// "SUMMARY:" and 65 letters leave two octets on the line.
		string summary = new string('a', 65) + "\U0001F4DF";

		string calendar = Write(Event(summary));

		Assert.Contains($"SUMMARY:{new string('a', 65)}\r\n \U0001F4DF\r\n", calendar, StringComparison.Ordinal);
	}

	[Fact]
	public void Write_TheSameSegmentLater_KeepsItsIdentifier()
	{
		CalendarEvent segment = Event("Ada");

		string first = CalendarWriter.Write([segment], new FixedClock(_start));
		string later = CalendarWriter.Write([segment with { End = segment.End.AddHours(1) }], new FixedClock(_start.AddDays(3)));

		Assert.Equal(Uid(first), Uid(later));

		static string Uid(string calendar) => Assert.Single(calendar.Split("\r\n"), static line => line.StartsWith("UID:", StringComparison.Ordinal));
	}

	private static CalendarEvent Event(string summary) => new(_source, _start, _start.AddHours(1), summary);

	private static string Write(params CalendarEvent[] events)
		=> CalendarWriter.Write(events, new FixedClock(new DateTime(2026, 2, 28, 12, 0, 0, DateTimeKind.Utc)));

	private sealed class FixedClock(DateTime now) : TimeProvider
	{
		public override DateTimeOffset GetUtcNow() => new(now);
	}
}
