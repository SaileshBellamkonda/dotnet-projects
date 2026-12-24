// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The spellings of <see cref="NetBoxInventoryOptions.CredentialDomainField"/> and the values each one reads of a device. Everything that depends on the spelling is here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetBoxCredentialDomainField
{
	private const string ROLE = "role";

	private const string SITE = "site";

	private const string TAG = "tag";

	private const string CUSTOM = "custom.";

	internal static bool IsValid(string field) =>
		field is ROLE or SITE or TAG
		|| (field.StartsWith(CUSTOM, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(field[CUSTOM.Length..]));

	// The values of the field, or null when it holds something that is no plain value.
	internal static IReadOnlyList<string>? ValuesOf(NetBoxDevice device, string field) => field switch
	{
		ROLE => OneOrNone(device.Role?.Name),
		SITE => OneOrNone(device.Site?.Name),
		TAG => [.. (device.Tags ?? []).Select(static tag => tag?.Name).OfType<string>()],
		_ => device.CustomFields is { } fields && fields.TryGetValue(field[CUSTOM.Length..], out JsonElement value) ? InventoryCustomValue.Read(value) : [],
	};

	private static IReadOnlyList<string> OneOrNone(string? value) => string.IsNullOrEmpty(value) ? [] : [value];
}
