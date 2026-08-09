// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>Finds the time zone that a browser names.</summary>
/// <remarks>
/// A browser may report a zone that has been renamed under its older name. The time zone data of a system holds such a
/// name only as a link to the new one, and a distribution may leave those links out.
/// </remarks>
internal static class BrowserZoneNames
{
	// The names a browser's Intl API lists (ICU keeps the first name a zone had) that are only links in the time zone
	// database, each with the name the database holds the zone under now.
	private static readonly FrozenDictionary<string, string> _renamed = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		["Africa/Asmera"] = "Africa/Asmara",
		["America/Buenos_Aires"] = "America/Argentina/Buenos_Aires",
		["America/Catamarca"] = "America/Argentina/Catamarca",
		["America/Cordoba"] = "America/Argentina/Cordoba",
		["America/Godthab"] = "America/Nuuk",
		["America/Indianapolis"] = "America/Indiana/Indianapolis",
		["America/Jujuy"] = "America/Argentina/Jujuy",
		["America/Louisville"] = "America/Kentucky/Louisville",
		["America/Mendoza"] = "America/Argentina/Mendoza",
		["Asia/Calcutta"] = "Asia/Kolkata",
		["Asia/Katmandu"] = "Asia/Kathmandu",
		["Asia/Rangoon"] = "Asia/Yangon",
		["Asia/Saigon"] = "Asia/Ho_Chi_Minh",
		["Atlantic/Faeroe"] = "Atlantic/Faroe",
		["Europe/Kiev"] = "Europe/Kyiv",
		["Pacific/Enderbury"] = "Pacific/Kanton",
		["Pacific/Ponape"] = "Pacific/Pohnpei",
		["Pacific/Truk"] = "Pacific/Chuuk",
	}.ToFrozenDictionary(StringComparer.Ordinal);

	/// <summary>Finds a time zone by the name a browser reports.</summary>
	/// <param name="name">The name, such as "Europe/Paris".</param>
	/// <param name="zone">The zone, or <see langword="null"/> when the system has none under that name or its new one.</param>
	/// <returns><see langword="true"/> when the zone was found.</returns>
	/// <remarks>The new name of a renamed zone is tried first, then the name as given, for data older than the renaming.</remarks>
	public static bool TryFind(string name, [NotNullWhen(true)] out TimeZoneInfo? zone)
		=> (_renamed.TryGetValue(name, out string? current) && TimeZoneInfo.TryFindSystemTimeZoneById(current, out zone))
			|| TimeZoneInfo.TryFindSystemTimeZoneById(name, out zone);
}
