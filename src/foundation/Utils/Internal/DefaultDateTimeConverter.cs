// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Internal;

/// <summary>
/// Timezone-aware implementation of <see cref="IDateTimeConverter"/> for converting and formatting datetime values.
/// </summary>
/// <remarks>
/// <para>
/// <b>Overview:</b> This class enables precise conversion between UTC and a specified timezone using <see cref="TimeZoneInfo"/> and supports both <see cref="DateTime"/> and <see cref="DateTimeOffset"/> types. It is designed for distributed, multi-region, and compliance-sensitive .NET applications.
/// </para>
/// <para>
/// <b>Key Features:</b>
/// <list type="bullet">
///   <item>Maintains a mapping of full timezone names to common abbreviations for user-friendly display.</item>
///   <item>Handles daylight saving time transitions and uses the correct abbreviation or full name as appropriate.</item>
///   <item>Ensures all <see cref="DateTime"/> values are treated as UTC for conversion consistency.</item>
///   <item>Provides formatting methods that append timezone abbreviations or names to the output string.</item>
///   <item>Supports extensibility for additional timezone mappings or formatting rules.</item>
///   <item>Thread-safe and immutable after construction for safe concurrent use.</item>
/// </list>
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
///   <item>Displaying user-facing timestamps in their local timezone with clear timezone context.</item>
///   <item>Converting audit or log timestamps from UTC to a business-specific timezone for reporting.</item>
///   <item>Formatting dates for APIs or UIs where explicit timezone information is required.</item>
///   <item>Standardizing date/time representations across microservices and APIs.</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b>
/// <list type="bullet">
///   <item>Relies on the system's timezone database; ensure the target timezone ID is valid on the host OS.</item>
///   <item>Abbreviation mappings can be extended by modifying the static dictionary.</item>
///   <item>The abbreviation tables cover five zones on purpose. A zone is found by the identifier the caller passed or by the Windows id of the resolved zone, so an IANA id such as <c>America/Chicago</c> prints like <c>Central Standard Time</c> (the mapping needs ICU). A zone outside the tables prints the caller's identifier in standard time and the system's daylight name in daylight time.</item>
///   <item>Integrates with dependency injection and configuration-driven timezone selection.</item>
/// </list>
/// </para>
/// <para>
/// <b>Security &amp; Performance:</b>
/// <list type="bullet">
///   <item>Immutable and thread-safe for reliability in concurrent environments.</item>
///   <item>Validates timezone identifiers at construction; throws if invalid.</item>
///   <item>Document all custom logic and edge cases for maintainability.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var converter = new DefaultDateTimeConverter("Central Standard Time");
/// DateTime utcNow = DateTime.UtcNow;
/// string formatted = converter.Format(utcNow);
/// // Output: "12/11/2025 2:58:31 PM CST"
/// </code>
/// </example>
/// <seealso cref="IDateTimeConverter"/>
/// <seealso cref="TimeZoneInfo"/>
/// <seealso cref="SortedDictionary{TKey, TValue}"/>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is created by the dependency injection container, through a keyed factory, and used as the implementation of IDateTimeConverter, so it is not actually unused.")]
internal sealed class DefaultDateTimeConverter(string timeZone) : IDateTimeConverter
{
	// Mapping of full timezone names to their common abbreviations for cleaner display
	private static readonly SortedDictionary<string, string> _timeZoneDayLightShortForms = new(StringComparer.OrdinalIgnoreCase)
	{
		{ "Central Standard Time", "CDT" },
		{ "Eastern Standard Time", "EDT" }
	};

	private static readonly SortedDictionary<string, string> _timeZoneShortForms = new(StringComparer.OrdinalIgnoreCase)
	{
		{ "Central Standard Time", "CST" },
		{ "Eastern Standard Time", "EST" },
		{ "India Standard Time", "IST" },
		{ "Coordinated Universal Time", "UTC" },
		{ "Greenwich Mean Time", "GMT" }
	};

	// Kept separately from _timeZoneInfo.StandardName: on non-Windows hosts, StandardName is an ICU/CLDR-derived
	// English name that can differ from the Windows registry name the caller passed in (e.g. "Asia/Tokyo" formats
	// as "Japan Standard Time" via ICU, not "Tokyo Standard Time"). Using the caller's own identifier keeps
	// Format output consistent across platforms.
	private readonly string _timeZoneDisplayName = timeZone;

	private readonly TimeZoneInfo _timeZoneInfo = ResolveTimeZone(timeZone);

	// The abbreviation tables are keyed by Windows names, so a zone given by its IANA id is looked up by its Windows id too.
	private string? WindowsId => field ??= TimeZoneInfo.TryConvertIanaIdToWindowsId(_timeZoneInfo.Id, out string? windowsId) ? windowsId : null;

	/// <summary>
	/// Initializes a new instance using UTC as the default timezone.
	/// </summary>
	/// <remarks>
	/// This parameterless constructor delegates to the primary constructor with "UTC" as the timezone.
	/// </remarks>
	public DefaultDateTimeConverter() : this("UTC")
	{
	}

	/// <summary>
	/// Resolves a timezone identifier to a <see cref="TimeZoneInfo"/>, falling back to a locally installed alias when the identifier's canonical name is not.
	/// </summary>
	/// <param name="timeZone">The target timezone identifier (e.g., "UTC", "Central Standard Time").</param>
	/// <returns>The resolved <see cref="TimeZoneInfo"/>.</returns>
	/// <exception cref="TimeZoneNotFoundException"><paramref name="timeZone"/> could not be resolved on the local system, even via a fallback alias.</exception>
	/// <remarks>
	/// <para>
	/// A Windows-style identifier (e.g. "India Standard Time") can convert, via the OS/ICU alias table, to a legacy IANA name (e.g. "Asia/Calcutta") that a minimal Linux timezone database does not carry, even though the same zone is installed under its current name (e.g. "Asia/Kolkata"). When the direct lookup fails for such an identifier, this falls back to any locally installed zone that itself converts back to the requested identifier.
	/// </para>
	/// </remarks>
	private static TimeZoneInfo ResolveTimeZone(string timeZone)
	{
		try
		{
			return TimeZoneInfo.FindSystemTimeZoneById(timeZone);
		}
		catch (TimeZoneNotFoundException) when (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZone, out _))
		{
			foreach (TimeZoneInfo zone in TimeZoneInfo.GetSystemTimeZones())
			{
				if (TimeZoneInfo.TryConvertIanaIdToWindowsId(zone.Id, out string? candidateWindowsId)
					&& string.Equals(candidateWindowsId, timeZone, StringComparison.Ordinal))
				{
					return zone;
				}
			}
			throw;
		}
	}

	/// <summary>
	/// Determines whether <see cref="DefaultDateTimeConverter(string)"/> can resolve a timezone identifier on the local system.
	/// </summary>
	/// <param name="timeZone">The timezone identifier to check.</param>
	/// <returns><see langword="true"/> when the identifier resolves, directly or through the alias fallback; otherwise, <see langword="false"/>.</returns>
	internal static bool CanResolveTimeZone(string timeZone)
	{
		if (string.IsNullOrWhiteSpace(timeZone))
		{
			return false;
		}

		if (TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out _))
		{
			return true;
		}

		// Only a Windows-style identifier has the alias fallback of ResolveTimeZone; any other name is final.
		if (!TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZone, out _))
		{
			return false;
		}

		try
		{
			_ = ResolveTimeZone(timeZone);
			return true;
		}
		catch (TimeZoneNotFoundException)
		{
			return false;
		}
	}

	/// <summary>
	/// Looks this converter's zone up in an abbreviation table.
	/// </summary>
	/// <param name="table">The table, keyed by Windows time zone names.</param>
	/// <param name="shortForm">The abbreviation, when the zone is in the table.</param>
	/// <returns><see langword="true"/> when the table has the zone; otherwise, <see langword="false"/>.</returns>
	private bool TryGetShortForm(SortedDictionary<string, string> table, [NotNullWhen(true)] out string? shortForm)
		=> table.TryGetValue(_timeZoneDisplayName, out shortForm)
			|| (WindowsId is { } windowsId && table.TryGetValue(windowsId, out shortForm));

	/// <inheritdoc/>
	public DateTime Convert(DateTime value)
		=> TimeZoneInfo.ConvertTimeFromUtc(value.ToUniversalTime(), _timeZoneInfo);

	/// <inheritdoc/>
	public DateTimeOffset Convert(DateTimeOffset value)
		=> TimeZoneInfo.ConvertTime(value, _timeZoneInfo);

	/// <inheritdoc/>
	public string Format(DateTime value, string? format = null)
	{
		DateTime dateTime = Convert(value);
		string dateTimeFormat = string.IsNullOrWhiteSpace(format) ? "G" : format;

		// Decide from the instant that is printed (the same UTC instant Convert uses), not from the original value, whose kind may be read differently.
		if (_timeZoneInfo.SupportsDaylightSavingTime
			&& _timeZoneInfo.IsDaylightSavingTime(value.ToUniversalTime()))
		{
			// Use short form if available, otherwise use full daylight name
			if (TryGetShortForm(_timeZoneDayLightShortForms, out string? daylightShortForm))
			{
				return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {daylightShortForm}";
			}
			return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {_timeZoneInfo.DaylightName}";
		}

		// Use short form if available, otherwise use full standard name
		if (TryGetShortForm(_timeZoneShortForms, out string? shortForm))
		{
			return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {shortForm}";
		}

		return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {_timeZoneDisplayName}";
	}

	/// <inheritdoc/>
	public string Format(DateTimeOffset value, string? format = null)
	{
		DateTimeOffset dateTime = Convert(value);
		string dateTimeFormat = string.IsNullOrWhiteSpace(format) ? "G" : format;

		// Decide from the converted instant, so the printed clock and the standard or daylight name agree.
		if (_timeZoneInfo.SupportsDaylightSavingTime
			&& _timeZoneInfo.IsDaylightSavingTime(dateTime))
		{
			// Use short form if available, otherwise use full daylight name
			if (TryGetShortForm(_timeZoneDayLightShortForms, out string? daylightShortForm))
			{
				return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {daylightShortForm}";
			}
			return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {_timeZoneInfo.DaylightName}";
		}

		// Use short form if available, otherwise use full standard name
		if (TryGetShortForm(_timeZoneShortForms, out string? shortForm))
		{
			return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {shortForm}";
		}

		return $"{dateTime.ToString(dateTimeFormat, CultureInfo.InvariantCulture)} {_timeZoneDisplayName}";
	}
}
