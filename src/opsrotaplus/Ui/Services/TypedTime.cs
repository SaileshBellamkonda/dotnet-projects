// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Ui.Services;

/// <summary>A time typed into a date and time input, read in the zone of the user.</summary>
/// <param name="Instant">The instant in UTC, with the offset the zone had then.</param>
/// <param name="Ambiguous">Whether the clock showed the typed time twice.</param>
internal sealed record TypedTime(DateTimeOffset Instant, bool Ambiguous)
{
	private static readonly string[] _formats = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];

	/// <summary>Gets the offset of the typed time, such as <c>+02:00</c>.</summary>
	public string Offset => (Instant.Offset < TimeSpan.Zero ? "-" : "+") + Instant.Offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture);

	/// <summary>Reads a typed time.</summary>
	/// <param name="text">The value of the input.</param>
	/// <param name="zone">The zone of the user.</param>
	/// <param name="later">Which of the two instants to take when the clock showed the time twice.</param>
	/// <param name="time">The time, when the text is one the clock of the zone showed.</param>
	/// <param name="skipped">Whether the clock of the zone jumped over the time.</param>
	public static bool TryRead(string? text, TimeZoneInfo zone, bool later, [NotNullWhen(true)] out TypedTime? time, out bool skipped)
	{
		time = null;
		skipped = false;

		if (!DateTime.TryParseExact(text, _formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime local))
		{
			return false;
		}

		if (zone.IsInvalidTime(local))
		{
			skipped = true;
			return false;
		}

		bool ambiguous = zone.IsAmbiguousTime(local);
		TimeSpan offset = zone.GetUtcOffset(local);

		if (ambiguous)
		{
			TimeSpan[] offsets = zone.GetAmbiguousTimeOffsets(local);

			// The larger offset is the earlier of the two instants.
			offset = later ? offsets.Min() : offsets.Max();
		}

		time = new TypedTime(new DateTimeOffset(local, offset), ambiguous);
		return true;
	}
}
