// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// How the components of the kit write instants and durations.
/// </summary>
internal static class TimeText
{
	/// <summary>
	/// The format of an instant: unambiguous, and with the offset so that the time zone shows.
	/// </summary>
	public const string DEFAULT_FORMAT = "yyyy-MM-dd HH:mm:ss zzz";

	private static readonly TimeSpan _frequentRefresh = TimeSpan.FromSeconds(15);

	private static readonly TimeSpan _rareRefresh = TimeSpan.FromMinutes(5);

	/// <summary>
	/// Writes an instant as the clock of a time zone shows it.
	/// </summary>
	/// <param name="value">The instant.</param>
	/// <param name="zone">The time zone.</param>
	/// <param name="format">A date and time format.</param>
	/// <returns>The text.</returns>
	public static string Absolute(DateTimeOffset value, TimeZoneInfo zone, string format)
		=> TimeZoneInfo.ConvertTime(value, zone).ToString(format, CultureInfo.InvariantCulture);

	/// <summary>
	/// Writes how long ago, or how far ahead, an instant is.
	/// </summary>
	/// <param name="value">The instant.</param>
	/// <param name="now">The current instant.</param>
	/// <param name="zone">The time zone of the date written for an instant a month or more away.</param>
	/// <returns>The text.</returns>
	public static string Relative(DateTimeOffset value, DateTimeOffset now, TimeZoneInfo zone)
	{
		bool ahead = value > now;
		TimeSpan distance = (now - value).Duration();

		if (distance >= TimeSpan.FromDays(30))
		{
			return Absolute(value, zone, "yyyy-MM-dd");
		}

		if (distance < TimeSpan.FromMinutes(1))
		{
			return ahead ? "in less than a minute" : "just now";
		}

		string amount = distance < TimeSpan.FromHours(1) ? Amount(distance.TotalMinutes, "min")
			: distance < TimeSpan.FromDays(1) ? Amount(distance.TotalHours, "h")
			: Amount(distance.TotalDays, "d");

		return ahead ? $"in {amount}" : $"{amount} ago";
	}

	/// <summary>
	/// Tells how soon a relative text may have to be written again.
	/// </summary>
	/// <param name="value">The instant.</param>
	/// <param name="now">The current instant.</param>
	/// <returns>The delay, or <see langword="null"/> when the text no longer changes noticeably.</returns>
	public static TimeSpan? RefreshAfter(DateTimeOffset value, DateTimeOffset now)
	{
		TimeSpan distance = (now - value).Duration();

		if (distance < TimeSpan.FromHours(1))
		{
			return _frequentRefresh;
		}

		return distance < TimeSpan.FromDays(1) ? _rareRefresh : null;
	}

	/// <summary>
	/// Writes a length of time with the two units that matter.
	/// </summary>
	/// <param name="length">The length; a negative one counts as zero.</param>
	/// <returns>The text, for example <c>250 ms</c>, <c>1.5 s</c> or <c>2 min 5 s</c>.</returns>
	public static string Length(TimeSpan length)
	{
		if (length < TimeSpan.Zero)
		{
			length = TimeSpan.Zero;
		}

		if (length < TimeSpan.FromSeconds(1))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{(int)length.TotalMilliseconds} ms");
		}

		if (length < TimeSpan.FromMinutes(1))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{length.TotalSeconds:0.##} s");
		}

		if (length < TimeSpan.FromHours(1))
		{
			return string.Create(CultureInfo.InvariantCulture, $"{length.Minutes} min {length.Seconds} s");
		}

		return length < TimeSpan.FromDays(1)
			? string.Create(CultureInfo.InvariantCulture, $"{length.Hours} h {length.Minutes} min")
			: string.Create(CultureInfo.InvariantCulture, $"{(int)length.TotalDays} d {length.Hours} h");
	}

	private static string Amount(double total, string unit)
		=> string.Create(CultureInfo.InvariantCulture, $"{(int)total} {unit}");
}
