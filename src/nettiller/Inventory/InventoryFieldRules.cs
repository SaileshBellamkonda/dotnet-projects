// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The limits that the text of an inventory entry is held to, for the sources that read it from another system.
/// </summary>
/// <remarks>
/// <para>
/// Text from a server is not trusted. A source checks every text it takes over with <see cref="IsValidText"/> and skips a device with a text that is refused, and it keeps the attributes of a device within the cap with
/// <see cref="LimitAttributes"/>. These rules do not replace <see cref="DeviceInventoryEntry.ToTarget"/>, which also refuses a blank name or host and a port out of range.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class InventoryFieldRules
{
	/// <summary>The most characters of a text field: a name, a host, or the name or value of an attribute.</summary>
	public const int MAX_FIELD_CHARS = 1024;

	/// <summary>The most attributes of one device.</summary>
	public const int MAX_ATTRIBUTES = 64;

	/// <summary>Tests whether a text can be taken into an inventory entry.</summary>
	/// <param name="value">The text.</param>
	/// <returns><see langword="true"/> when the text is not <see langword="null"/>, has at most <see cref="MAX_FIELD_CHARS"/> characters and holds no control character and no Unicode line or paragraph separator (U+2028, U+2029).</returns>
	/// <remarks>An empty text passes. Whether a field may be empty is a matter of the field.</remarks>
	public static bool IsValidText([NotNullWhen(true)] string? value) =>
		value is not null
		&& value.Length <= MAX_FIELD_CHARS
		&& !value.Any(static character => char.IsControl(character) || character is '\u2028' or '\u2029');

	/// <summary>Keeps the first <see cref="MAX_ATTRIBUTES"/> attributes of a device and drops the others.</summary>
	/// <param name="attributes">The attributes, the most important ones first. Of two with one name the first counts.</param>
	/// <returns>A new map that compares names exactly.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="attributes"/> is <see langword="null"/>.</exception>
	/// <remarks>Too many attributes are no reason to lose a device, so they are dropped and not refused. The texts are not checked here; see <see cref="IsValidText"/>.</remarks>
	public static IReadOnlyDictionary<string, string> LimitAttributes(IEnumerable<KeyValuePair<string, string>> attributes)
	{
		ArgumentNullException.ThrowIfNull(attributes);

		Dictionary<string, string> kept = new(StringComparer.Ordinal);
		foreach ((string name, string value) in attributes)
		{
			_ = kept.TryAdd(name, value);
			if (kept.Count == MAX_ATTRIBUTES)
			{
				break;
			}
		}

		return kept.ToFrozenDictionary(StringComparer.Ordinal);
	}
}
