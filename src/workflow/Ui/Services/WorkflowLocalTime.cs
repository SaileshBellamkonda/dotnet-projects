// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Moves instants between the date and time inputs of a browser, which hold the local time of the user, the addresses,
/// which hold UTC, and the API.
/// </summary>
internal static class WorkflowLocalTime
{
	private const string INPUT_FORMAT = "yyyy-MM-dd'T'HH:mm";

	private const string QUERY_FORMAT = "yyyy-MM-dd'T'HH:mm:ss'Z'";

	private static readonly string[] _inputFormats = [INPUT_FORMAT, "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"];

	/// <summary>Gets the time zone the user's times are in.</summary>
	/// <param name="browserZone">The zone <c>BrowserTimeZone</c> read from the browser, or <see langword="null"/>.</param>
	/// <param name="services">The services of the component, whose clock tells the zone when the browser did not.</param>
	/// <returns>The zone.</returns>
	public static TimeZoneInfo ZoneOf(TimeZoneInfo? browserZone, IServiceProvider services)
		=> browserZone ?? Clock(services).LocalTimeZone;

	/// <summary>Gets the clock of the host: its registered <see cref="TimeProvider"/>, or the system clock.</summary>
	/// <param name="services">The services of the component.</param>
	/// <returns>The clock.</returns>
	public static TimeProvider Clock(IServiceProvider services)
		=> services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System;

	/// <summary>Reads what a <c>datetime-local</c> input holds as an instant.</summary>
	/// <param name="text">The text of the input; blank means no instant.</param>
	/// <param name="zone">The zone the text is a time of.</param>
	/// <param name="instant">The instant in UTC, or <see langword="null"/> for a blank text.</param>
	/// <returns>
	/// <see langword="false"/> when the text is not a date and time, or names a time the zone skips, as the start of
	/// daylight saving time does.
	/// </returns>
	public static bool TryToUtc(string? text, TimeZoneInfo zone, out DateTimeOffset? instant)
	{
		instant = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}

		if (!DateTime.TryParseExact(text.Trim(), _inputFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime local)
			|| zone.IsInvalidTime(local))
		{
			return false;
		}

		instant = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
		return true;
	}

	/// <summary>Writes an instant as a <c>datetime-local</c> input holds it.</summary>
	/// <param name="instant">The instant, or <see langword="null"/>.</param>
	/// <param name="zone">The zone to write its time in.</param>
	/// <returns>The text, to the minute, or <see langword="null"/> without an instant.</returns>
	public static string? ToInput(DateTimeOffset? instant, TimeZoneInfo zone)
		=> instant is { } value ? TimeZoneInfo.ConvertTime(value, zone).ToString(INPUT_FORMAT, CultureInfo.InvariantCulture) : null;

	/// <summary>Writes an instant as an address holds it: in UTC, so that a shared address means the same to everyone.</summary>
	/// <param name="instant">The instant, or <see langword="null"/>.</param>
	/// <returns>The text, or <see langword="null"/> without an instant.</returns>
	public static string? ToQuery(DateTimeOffset? instant)
		=> instant is { } value ? value.UtcDateTime.ToString(QUERY_FORMAT, CultureInfo.InvariantCulture) : null;

	/// <summary>Reads an instant from an address.</summary>
	/// <param name="text">The value of the query, or <see langword="null"/>.</param>
	/// <returns>The instant, or <see langword="null"/> when there is none or it cannot be read.</returns>
	public static DateTimeOffset? FromQuery(string? text)
		=> DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset instant)
			? instant
			: null;
}
